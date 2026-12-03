using System.Diagnostics;
using NextGenIsland.Core;
using NextGenIsland.Services;

namespace NextGenIsland;

// Voice commands, part 2: reminders and timers, finding files, dark mode, Wi-Fi/Bluetooth, power mode and media control.
public partial class MainWindow
{
    private async Task<(string Message, bool Ok)> RunMoreVoiceActionAsync(VoiceAction a)
    {
        switch (a.Kind)
        {
            case VoiceActionKind.Timer:
            {
                AddVoiceReminder("Timer finished (" + DurationText(a.Value) + ")", a.Value, isTimer: true);
                return ("Timer set for " + DurationText(a.Value), true);
            }
            case VoiceActionKind.CancelTimer:
            {
                var live = LiveTimers();
                if (live.Count == 0) return ("No timer is running", false);
                var cancelled = a.Value == 1 ? live : live.Take(1).ToList();
                foreach (var t in cancelled) { _reminders.Remove(t); _alerted.Remove(t.Id); }
                SaveReminders();
                RefreshAfterReminderChange();
                return (cancelled.Count > 1 ? "Cancelled " + cancelled.Count + " timers" : "Timer cancelled", true);
            }
            case VoiceActionKind.TimerLeft:
            {
                var live = LiveTimers();
                if (live.Count == 0) return ("No timer is running", false);
                var t = live[0];
                string left = TimeLeftText(TimerRemaining(t, DateTime.Now)) + " left";
                return (t.PausedSeconds.HasValue ? left + " (paused)" : left, true);
            }
            case VoiceActionKind.PauseTimer:
            {
                var live = LiveTimers();
                var t = live.FirstOrDefault(x => !x.PausedSeconds.HasValue);
                if (t == null) return (live.Count > 0 ? "Timer is already paused" : "No timer is running", false);
                t.PausedSeconds = Math.Max(1, (int)Math.Ceiling(TimerRemaining(t, DateTime.Now)));
                t.Due = null;
                _alerted.Remove(t.Id);
                SaveReminders();
                RefreshAfterReminderChange();
                return ("Timer paused", true);
            }
            case VoiceActionKind.ResumeTimer:
            {
                var t = LiveTimers().FirstOrDefault(x => x.PausedSeconds.HasValue);
                if (t == null) return ("No paused timer", false);
                t.Due = DateTime.Now.AddSeconds(t.PausedSeconds!.Value);
                t.PausedSeconds = null;
                _alerted.Remove(t.Id);
                SaveReminders();
                RefreshAfterReminderChange();
                return ("Timer resumed", true);
            }
            case VoiceActionKind.AddTimerTime:
            {
                var t = LiveTimers().FirstOrDefault();
                if (t == null || a.Value <= 0) return ("No timer is running", false);
                if (t.PausedSeconds.HasValue) t.PausedSeconds += a.Value;
                else t.Due = t.Due!.Value.AddSeconds(a.Value);
                t.TimerSeconds += a.Value;   // keeps the ring's full circle in step with the longer timer
                SaveReminders();
                RefreshAfterReminderChange();
                return ("Added " + DurationText(a.Value) + " to the timer", true);
            }
            case VoiceActionKind.SnoozeReminder:
            {
                var r = NextReminder(requireTime: true);   // the one that is due (or overdue) first
                if (r == null) return ("No reminder to snooze", false);
                r.Due = DateTime.Now.AddSeconds(a.Value);
                _alerted.Remove(r.Id);
                SaveReminders();
                RefreshAfterReminderChange();
                return ("Snoozed " + DurationText(a.Value) + ": " + ShortText(r.Text), true);
            }
            case VoiceActionKind.CompleteReminder:
            {
                var r = NextReminder(requireTime: false);
                if (r == null) return ("No reminder to finish", false);
                CompleteReminder(r);
                return ("Done: " + ShortText(r.Text), true);
            }
            case VoiceActionKind.ListReminders:
            {
                var open = SortedReminders().Where(x => x.TimerSeconds == 0).ToList();
                if (open.Count == 0) return ("No reminders", true);
                string due = DueLabel(open[0]);
                string head = open.Count == 1 ? "1 reminder" : open.Count + " reminders";
                return (head + ". Next: " + ShortText(open[0].Text) + (due.Length > 0 ? ", " + due : ""), true);
            }
            case VoiceActionKind.ClearNotifications:
            {
                if (_notificationService.History.Count == 0) return ("No notifications", true);
                _notificationService.ClearHistory();
                return ("Notifications cleared", true);
            }
            case VoiceActionKind.ReadNotifications:
            {
                var history = _notificationService.History;
                var items = history.Take(a.Value > 0 ? a.Value : 3).ToList();
                if (items.Count == 0) return ("No notifications", true);
                try
                {
                    await _speaker.SpeakAsync(NotificationSpeech(items, history.Count - items.Count));
                }
                catch (Exception ex)
                {
                    AppLog.Write("Could not read notifications aloud", ex);
                    return ("Couldn't read aloud", false);
                }
                return (items.Count == 1 ? "Reading the latest notification" : "Reading " + items.Count + " notifications", true);
            }
            case VoiceActionKind.StopReading:
            {
                _speaker.Stop();
                return ("Stopped", true);
            }
            case VoiceActionKind.Remind:
            {
                string text = string.IsNullOrWhiteSpace(a.Text) ? "Reminder" : Capitalize(a.Text);
                AddVoiceReminder(text, a.Value);
                return (a.Value > 0 ? "Reminder in " + DurationText(a.Value) : "Reminder added", true);
            }
            case VoiceActionKind.FindFile:
                return await FindAndOpenFileAsync(a.Text, "Couldn't find " + a.Text);

            case VoiceActionKind.DarkMode:
            {
                bool dark = a.Value == 2 ? !SystemTheme.IsDark() : a.Value == 1;
                return SystemTheme.SetDark(dark) ? (dark ? "Dark mode on" : "Light mode on", true) : ("Couldn't change the theme", false);
            }
            case VoiceActionKind.Wifi:
            case VoiceActionKind.Bluetooth:
            {
                bool wifi = a.Kind == VoiceActionKind.Wifi;
                string label = wifi ? "Wi-Fi" : "Bluetooth";
                var states = await _devices.GetRadiosAsync();
                bool present = wifi ? states.WifiPresent : states.BluetoothPresent;
                if (!present) return (label + " isn't available on this PC", false);
                bool current = wifi ? states.WifiOn : states.BluetoothOn;
                bool want = a.Value == 2 ? !current : a.Value == 1;
                bool ok = await _devices.SetRadioAsync(
                    wifi ? Windows.Devices.Radios.RadioKind.WiFi : Windows.Devices.Radios.RadioKind.Bluetooth, want);
                return ok ? (label + (want ? " on" : " off"), true) : ("Windows didn't allow changing " + label, false);
            }
            case VoiceActionKind.PowerMode:
            {
                var mode = a.Value switch { 2 => PowerMode.Performance, 1 => PowerMode.Balanced, _ => PowerMode.Efficiency };
                string name = mode switch { PowerMode.Performance => "Performance", PowerMode.Balanced => "Balanced", _ => "Battery saver" };
                return _devices.SetPowerMode(mode) ? (name + " mode", true) : ("Power mode isn't available on this PC", false);
            }
            case VoiceActionKind.MediaPlay:
            case VoiceActionKind.MediaPause:
            {
                var st = await _mediaService.RefreshMediaStateAsync();
                if (!st.HasMedia) return ("Nothing is playing", false);
                bool wantPlay = a.Kind == VoiceActionKind.MediaPlay;
                if (st.IsPlaying == wantPlay) return (wantPlay ? "Already playing" : "Already paused", true);
                await _mediaService.TogglePlayPauseAsync();
                return (wantPlay ? "Playing" : "Paused", true);
            }
            case VoiceActionKind.MediaNext:
                return await _mediaService.SkipNextAsync() ? ("Next track", true) : ("Nothing to skip", false);
            case VoiceActionKind.MediaPrevious:
                return await _mediaService.SkipPreviousAsync() ? ("Previous track", true) : ("Nothing to go back to", false);
            default:
                return ("Can't do \u201C" + a.Text + "\u201D yet", false);
        }
    }

    private async Task<(string Message, bool Ok)> FindAndOpenFileAsync(string query, string notFound)
    {
        var found = await Task.Run(() => FileFinder.Find(query));
        if (found == null) return (notFound, false);
        try
        {
            Process.Start(new ProcessStartInfo(found.Path) { UseShellExecute = true });
            return ("Opened " + found.Name + (found.Folder.Length > 0 ? " in " + found.Folder : ""), true);
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not open found file", ex);
            return ("Found " + found.Name + " but couldn't open it", false);
        }
    }

    // Reminders made by voice land in the Reminders tab and fire like any other reminder; seconds <= 0 means "no time".
    // isTimer marks a countdown timer: it also gets the progress ring on the pill (see MainWindow.TimerRing.cs).
    private void AddVoiceReminder(string text, int secondsFromNow, bool isTimer = false)
    {
        _reminders.Insert(0, new ReminderItem
        {
            Text = text.Length > 120 ? text[..120] : text,
            Due = secondsFromNow > 0 ? DateTime.Now.AddSeconds(secondsFromNow) : null,
            Repeat = "Once",
            TimerSeconds = isTimer && secondsFromNow > 0 ? secondsFromNow : 0
        });
        SaveReminders();
        RefreshAfterReminderChange();
    }

    private readonly Speaker _speaker = new();

    // What is said for "read my notifications": newest first, each as "App. Title. Message.", then how many were left out.
    private static string NotificationSpeech(IReadOnlyList<IslandNotification> items, int notRead)
    {
        static string Clean(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"https?://\S+", "a link");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length <= 200 ? s : s[..200];
        }

        var parts = new List<string>();
        foreach (var n in items)
        {
            string app = Clean(n.AppName), title = Clean(n.Title), message = Clean(n.Message);
            var line = new List<string>();
            if (app.Length > 0) line.Add(app);
            if (title.Length > 0 && !string.Equals(title, app, StringComparison.OrdinalIgnoreCase)) line.Add(title);
            if (message.Length > 0 && !string.Equals(message, title, StringComparison.OrdinalIgnoreCase)) line.Add(message);
            if (line.Count > 0) parts.Add(string.Join(". ", line) + ".");
        }
        if (parts.Count == 0) return "Your notifications are empty.";
        if (notRead > 0) parts.Add(notRead == 1 ? "And one more." : "And " + notRead + " more.");
        return string.Join(" ", parts);
    }

    // The reminder a spoken "snooze" or "done" applies to: the first in the Reminders list (overdue ones lead), never a timer.
    private ReminderItem? NextReminder(bool requireTime)
        => SortedReminders().FirstOrDefault(x => x.TimerSeconds == 0 && (!requireTime || x.Due.HasValue));

    // Same as pressing a row's round "done" button: a repeating reminder moves to its next time, any other one is removed.
    private void CompleteReminder(ReminderItem r)
    {
        if (r.Due.HasValue && r.Repeat != "Once")
        {
            var step = r.Repeat == "Weekly" ? TimeSpan.FromDays(7) : TimeSpan.FromDays(1);
            var next = r.Due.Value + step;
            while (next <= DateTime.Now) next += step;
            r.Due = next;
        }
        else
        {
            _reminders.Remove(r);
        }
        _alerted.Remove(r.Id);
        SaveReminders();
        RefreshAfterReminderChange();
    }

    private static string ShortText(string s) => s.Length <= 32 ? s : s[..31] + "...";

    private void RefreshAfterReminderChange()
    {
        if (ViewReminders.Visibility == System.Windows.Visibility.Visible) RenderReminders();
        UpdateCompactText();
    }

    private static string DurationText(int seconds)
    {
        if (seconds >= 3600 && seconds % 3600 == 0) { int h = seconds / 3600; return h + (h == 1 ? " hour" : " hours"); }
        if (seconds >= 3600) return (seconds / 3600) + " h " + (seconds % 3600 / 60) + " min";
        if (seconds >= 60 && seconds % 60 == 0) { int m = seconds / 60; return m + (m == 1 ? " minute" : " minutes"); }
        if (seconds >= 60) return (seconds / 60) + " min " + (seconds % 60) + " s";
        return seconds + (seconds == 1 ? " second" : " seconds");
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
