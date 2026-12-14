using System;

namespace Sweeply.App.Helpers
{
    public static class FormatHelper
    {
        private static readonly string[] Suffixes = { "B", "KB", "MB", "GB", "TB" };

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            int counter = 0;
            decimal number = bytes;
            while (Math.Round(number / 1024) >= 1 && counter < Suffixes.Length - 1)
            {
                number /= 1024;
                counter++;
            }
            return $"{number:n2} {Suffixes[counter]}";
        }
    }
}
