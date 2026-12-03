using System.Globalization;
using System.Text.RegularExpressions;

namespace NextGenIsland.Core;

// A reminder whose time was written inside the text.
public sealed record TypedReminder(string Text, DateTime Due, string Repeat);

// Understands a time typed into the Reminders box: "call mom in 10 minutes", "gym at 6 pm", "pay rent tomorrow",
// "take pills at 9 am every day". Only clear phrases count, so "meet at 5" or "room at 12 Main St" stay plain text.
public static class TypedReminderParser
{
    private static readonly Regex InRx = new(
        @"\bin\s+(?:(?<n>\d+(?:\.\d+)?)|(?<a>an?)|(?<h>half an?))\s+(?<u>seconds?|secs?|minutes?|mins?|hours?|hrs?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AtRx = new(
        @"\bat\s+(?<h>\d{1,2})(?::(?<m>\d{2}))?\s*(?<ap>am|pm)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TomorrowRx = new(@"\btomorrow\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DailyRx = new(@"\b(?:every\s+day|everyday|daily|each\s+day)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex WeeklyRx = new(@"\b(?:every\s+week|weekly|each\s+week)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Returns null when the text holds no time, or nothing is left to remind once the time words are taken out.
    public static TypedReminder? Parse(string text, DateTime now)
    {
        string task = text;
        DateTime? due = null;

        var inMatch = InRx.Match(task);
        if (inMatch.Success)
        {
            double n = inMatch.Groups["n"].Success
                ? double.Parse(inMatch.Groups["n"].Value, CultureInfo.InvariantCulture)
                : inMatch.Groups["h"].Success ? 0.5 : 1;
            string unit = inMatch.Groups["u"].Value.ToLowerInvariant();
            double seconds = n * (unit.StartsWith('h') ? 3600 : unit.StartsWith('m') ? 60 : 1);
            if (seconds >= 1)
            {
                due = now.AddSeconds(seconds);
                task = task.Remove(inMatch.Index, inMatch.Length);
            }
        }
        else
        {
            bool tomorrow = TomorrowRx.IsMatch(task);
            var at = AtRx.Match(task);
            if (at.Success && TryClock(at, out int hour, out int minute))
            {
                var t = now.Date.AddHours(hour).AddMinutes(minute);
                if (tomorrow) t = t.AddDays(1);
                else if (t <= now) t = t.AddDays(1);   // already past today: the next one is tomorrow
                due = t;
                task = task.Remove(at.Index, at.Length);
            }
            else if (tomorrow)
            {
                due = now.Date.AddDays(1).AddHours(9);   // "tomorrow" alone means 9:00
            }
            if (tomorrow && due.HasValue) task = TomorrowRx.Replace(task, " ", 1);
        }
        if (!due.HasValue || due.Value <= now) return null;

        string repeat = "Once";
        if (DailyRx.IsMatch(task)) { repeat = "Daily"; task = DailyRx.Replace(task, " ", 1); }
        else if (WeeklyRx.IsMatch(task)) { repeat = "Weekly"; task = WeeklyRx.Replace(task, " ", 1); }

        task = Regex.Replace(task, @"\s+", " ").Trim(' ', ',', '.', '-', ';');
        if (task.Length == 0) return null;
        return new TypedReminder(char.ToUpperInvariant(task[0]) + task[1..], due.Value, repeat);
    }

    // "at 6 pm", "at 6:30 pm" and "at 17:30" count. A bare "at 5" does not (it could be anything).
    private static bool TryClock(Match m, out int hour, out int minute)
    {
        hour = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture);
        minute = m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
        if (minute > 59) return false;

        if (m.Groups["ap"].Success)
        {
            if (hour < 1 || hour > 12) return false;
            bool pm = m.Groups["ap"].Value.Equals("pm", StringComparison.OrdinalIgnoreCase);
            hour = hour % 12 + (pm ? 12 : 0);
            return true;
        }
        return m.Groups["m"].Success && hour >= 13 && hour <= 23;   // 24-hour time such as 17:30
    }
}
