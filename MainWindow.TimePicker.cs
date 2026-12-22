using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NextGenIsland;

// Reminder time picker: pick a day, then type or step the hour and minute. Drawn inline over the Reminders list
// (no calendar or pop-up windows, so it behaves inside the island's transparent window).
public partial class MainWindow
{
    private DateTime? _customDue;   // the time chosen for the next reminder; null = no time
    private DateTime _pick;         // the value the picker is showing

    private bool PickerUses24h => _settings.Use24HourClock;

    private static DateTime TrimToMinute(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);

    private static DateTime RoundUp5(DateTime t)
    {
        t = TrimToMinute(t);
        return t.AddMinutes((5 - t.Minute % 5) % 5);
    }

    // Text for the time chip next to the reminder box.
    private string WhenLabel()
    {
        if (_customDue is not { } d) return "No time";
        int offset = (d.Date - DateTime.Today).Days;
        return (offset == 0 ? "" : offset == 1 ? "Tomorrow " : d.ToString("ddd ")) + ClockText(d);
    }

    private void WhenButton_Click(object sender, RoutedEventArgs e)
    {
        if (TimePickerPanel.Visibility == Visibility.Visible) { ApplyTypedTime(); CloseTimePicker(); return; }
        _pick = _customDue ?? RoundUp5(DateTime.Now.AddMinutes(10));
        _customDue = _pick;
        TimePickerPanel.Visibility = Visibility.Visible;
        RefreshPicker();
    }

    private void CloseTimePicker() => TimePickerPanel.Visibility = Visibility.Collapsed;

    private void PickClear_Click(object sender, RoutedEventArgs e) => ResetTimePicker();

    private void PickDone_Click(object sender, RoutedEventArgs e) { ApplyTypedTime(); CloseTimePicker(); }

    // Back to "No time" (also used after a reminder is added).
    private void ResetTimePicker()
    {
        _customDue = null;
        UpdateComposerChips();
        CloseTimePicker();
    }

    // If a number was just typed and not confirmed yet, take it before doing anything else.
    private void TakeTyped()
    {
        if (PickHourText.IsKeyboardFocusWithin || PickMinText.IsKeyboardFocusWithin) ApplyTypedTime();
    }

    // Typing a time: click the hour or minute, type the number, press Enter or click elsewhere.
    private void PickBox_Focus(object sender, KeyboardFocusChangedEventArgs e) => (sender as TextBox)?.SelectAll();

    private void PickBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Tab)
        {
            ApplyTypedTime();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void PickHour_Lost(object sender, KeyboardFocusChangedEventArgs e) => ApplyTypedTime();
    private void PickMin_Lost(object sender, KeyboardFocusChangedEventArgs e) => ApplyTypedTime();

    private void ApplyTypedTime()
    {
        if (TimePickerPanel.Visibility != Visibility.Visible) return;
        int hour = _pick.Hour, minute = _pick.Minute;

        if (int.TryParse(PickHourText.Text.Trim(), out int h) && h >= 0 && h <= 23)
        {
            if (PickerUses24h) hour = h;
            else if (h > 12) hour = h;                          // typed 13-23: treat as 24-hour
            else hour = h % 12 + (_pick.Hour >= 12 ? 12 : 0);   // 1-12 keeps the current AM/PM (12 = 12 o'clock)
        }
        if (int.TryParse(PickMinText.Text.Trim(), out int m) && m >= 0 && m <= 59) minute = m;

        _pick = _pick.Date.AddHours(hour).AddMinutes(minute);
        CommitPick();
    }

    private void PickDay_Click(object sender, RoutedEventArgs e)
    {
        TakeTyped();
        int offset = (_pick.Date - DateTime.Today).Days;
        _pick = DateTime.Today.AddDays((offset + 1) % 7).Add(_pick.TimeOfDay);
        CommitPick();
    }

    private void PickHourUp_Click(object sender, RoutedEventArgs e) => StepHour(1);
    private void PickHourDown_Click(object sender, RoutedEventArgs e) => StepHour(-1);
    private void PickMinUp_Click(object sender, RoutedEventArgs e) => StepMinute(1);
    private void PickMinDown_Click(object sender, RoutedEventArgs e) => StepMinute(-1);

    private void PickHour_Wheel(object sender, MouseWheelEventArgs e) { StepHour(e.Delta > 0 ? 1 : -1); e.Handled = true; }
    private void PickMin_Wheel(object sender, MouseWheelEventArgs e) { StepMinute(e.Delta > 0 ? 1 : -1); e.Handled = true; }

    private void PickAmPm_Click(object sender, RoutedEventArgs e)
    {
        TakeTyped();
        _pick = _pick.AddHours(_pick.Hour >= 12 ? -12 : 12);
        CommitPick();
    }

    private void StepHour(int delta)
    {
        TakeTyped();
        int h = _pick.Hour;
        if (PickerUses24h) h = (h + delta + 24) % 24;
        else h = (h % 12 + delta + 12) % 12 + (h >= 12 ? 12 : 0);   // stay within AM or PM
        _pick = _pick.Date.AddHours(h).AddMinutes(_pick.Minute);
        CommitPick();
    }

    private void StepMinute(int delta)
    {
        TakeTyped();
        int m = _pick.Minute;
        int next = delta > 0 ? (m / 5 + 1) * 5 : (m % 5 == 0 ? m - 5 : m / 5 * 5);
        next = (next + 60) % 60;
        _pick = _pick.Date.AddHours(_pick.Hour).AddMinutes(next);
        CommitPick();
    }

    private void CommitPick()
    {
        // A time that has already passed means the next day.
        while (_pick <= DateTime.Now) _pick = _pick.AddDays(1);
        _customDue = _pick;
        RefreshPicker();
    }

    private void RefreshPicker()
    {
        int offset = (_pick.Date - DateTime.Today).Days;
        PickDayButton.Content = offset == 0 ? "Today" : offset == 1 ? "Tomorrow" : _pick.ToString("ddd d");
        PickHourText.Text = PickerUses24h ? _pick.Hour.ToString("00") : (_pick.Hour % 12 == 0 ? 12 : _pick.Hour % 12).ToString();
        PickMinText.Text = _pick.Minute.ToString("00");
        PickAmPmButton.Visibility = PickerUses24h ? Visibility.Collapsed : Visibility.Visible;
        PickAmPmButton.Content = _pick.Hour >= 12 ? "PM" : "AM";
        UpdateComposerChips();
    }
}
