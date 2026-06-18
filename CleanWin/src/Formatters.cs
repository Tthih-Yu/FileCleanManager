using System;
using System.Globalization;
using System.Text;

namespace CleanWin
{
    public static class Formatters
    {
        public static string FormatBytes(this long bytes)
        {
            if (bytes <= 0L) return "0 B";
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unitIndex = 0;
            while (value >= 1024.0 && unitIndex < units.Length - 1)
            {
                value /= 1024.0;
                unitIndex++;
            }
            if (unitIndex == 0) return ((long)value).ToString(CultureInfo.CurrentCulture) + " " + units[unitIndex];
            return value.ToString("0.0", CultureInfo.CurrentCulture) + " " + units[unitIndex];
        }

        public static string FormatDateTime(this long unixMilliseconds)
        {
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return epoch.AddMilliseconds(unixMilliseconds).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
        }

        public static long ToUnixTimeMillisecondsCompat(this DateTimeOffset dateTime)
        {
            DateTimeOffset epoch = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);
            return (long)(dateTime.ToUniversalTime() - epoch).TotalMilliseconds;
        }

        public static long ToUnixMilliseconds(this DateTime dateTime)
        {
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return (long)(dateTime.ToUniversalTime() - epoch).TotalMilliseconds;
        }

        public static string CleanExtension(string extension)
        {
            if (extension == null) return "";
            return extension.Trim().TrimStart('.').ToLowerInvariant();
        }

        public static string Base64Encode(string value)
        {
            if (value == null) value = "";
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        }

        public static string Base64Decode(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }
    }
}
