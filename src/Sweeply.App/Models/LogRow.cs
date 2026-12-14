using System;

namespace Sweeply.App.Models
{
    /// <summary>Wiersz dziennika akcji w ladnej liscie (ustawienia -> Dziennik akcji).</summary>
    public class LogRow
    {
        public string Time { get; set; } = string.Empty;
        public string Day { get; set; } = string.Empty;
        public string Module { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;

        public static LogRow From(ActionLogEntry e)
        {
            var t = e.TimestampUtc.ToLocalTime();
            return new LogRow
            {
                Time = t.ToString("HH:mm:ss"),
                Day = t.ToString("dd.MM.yyyy"),
                Module = e.Module,
                Action = e.Action,
                Details = e.Details
            };
        }
    }
}
