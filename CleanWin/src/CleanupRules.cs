using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CleanWin
{
    public sealed class CleanupRule
    {
        public string Id;
        public string Title;
        public string Description;
        public int RiskLevel;
        public readonly HashSet<string> PathKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> NameSuffixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> NamePrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool Matches(ScannedFile file)
        {
            string path = WindowsStorageSafety.Normalize(file.Path);
            string name = (file.Name ?? "").ToLowerInvariant();
            return PathKeywords.Any(k => path.Contains(k.ToLowerInvariant())) ||
                NameSuffixes.Any(k => name.EndsWith(k.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase)) ||
                NamePrefixes.Any(k => name.StartsWith(k.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase));
        }
    }

    public static class CleanupRuleLibrary
    {
        public static readonly List<CleanupRule> DefaultRules = new List<CleanupRule>
        {
            Rule(
                "logs",
                "日志文件",
                "常见运行日志、崩溃日志和调试日志。",
                1,
                new[] { "/logs/", "/log/", "/crash/", "/crashes/" },
                new[] { ".log", ".trace", ".stacktrace", ".dmp" },
                null),
            Rule(
                "temporary",
                "临时文件",
                "下载中断、临时缓存和可重建的临时文件。",
                1,
                new[] { "/tmp/", "/temp/", "/temporary/", "/cache/" },
                new[] { ".tmp", ".temp", ".part", ".crdownload", ".download" },
                null),
            Rule(
                "thumbnails",
                "缩略图缓存",
                "图片、视频和应用生成的缩略图缓存。",
                1,
                new[] { "/thumb/", "/thumbs/", "/thumbnail/", "/thumbnails/" },
                null,
                null),
            Rule(
                "backup_old",
                "旧备份文件",
                ".bak、.old、.backup 等旧备份文件，删除前建议确认。",
                2,
                null,
                new[] { ".bak", ".old", ".backup", ".orig" },
                null),
            Rule(
                "browser_cache",
                "浏览器/网络缓存",
                "浏览器、WebView、下载器和网络请求库留下的缓存文件。",
                1,
                new[] { "/cache/", "/code cache/", "/gpucache/", "/http cache/", "/network/" },
                null,
                null)
        };

        private static CleanupRule Rule(string id, string title, string description, int riskLevel, string[] paths, string[] suffixes, string[] prefixes)
        {
            CleanupRule rule = new CleanupRule
            {
                Id = id,
                Title = title,
                Description = description,
                RiskLevel = riskLevel
            };
            if (paths != null) foreach (string item in paths) rule.PathKeywords.Add(item);
            if (suffixes != null) foreach (string item in suffixes) rule.NameSuffixes.Add(item);
            if (prefixes != null) foreach (string item in prefixes) rule.NamePrefixes.Add(item);
            return rule;
        }
    }

    public static class WindowsStorageSafety
    {
        private static readonly string WindowsDir = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        private static readonly string ProgramFiles = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        private static readonly string ProgramFilesX86 = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        private static readonly string SystemDir = Normalize(Environment.SystemDirectory);
        private static readonly string UserProfile = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        private static readonly string[] SensitiveFragments =
        {
            "/windows/",
            "/program files/",
            "/program files (x86)/",
            "/programdata/microsoft/",
            "/system volume information/",
            "/$recycle.bin/",
            "/appdata/local/packages/",
            "/appdata/local/microsoft/windows/",
            "/appdata/roaming/microsoft/windows/",
            "/onedrive/settings/"
        };

        public static bool IsSensitivePath(string path)
        {
            string normalized = Normalize(path);
            if (String.IsNullOrEmpty(normalized)) return true;
            if (StartsWithPath(normalized, WindowsDir)) return true;
            if (StartsWithPath(normalized, SystemDir)) return true;
            if (StartsWithPath(normalized, ProgramFiles)) return true;
            if (!String.IsNullOrEmpty(ProgramFilesX86) && StartsWithPath(normalized, ProgramFilesX86)) return true;
            for (int i = 0; i < SensitiveFragments.Length; i++)
            {
                if (normalized.Contains(SensitiveFragments[i])) return true;
            }
            return false;
        }

        public static bool IsDefaultSafeRoot(string path)
        {
            string normalized = Normalize(path);
            return StartsWithPath(normalized, UserProfile) && !IsSensitivePath(normalized);
        }

        public static string WarningFor(IEnumerable<ScannedFile> files)
        {
            int sensitiveCount = files.Count(f => IsSensitivePath(f.Path));
            if (sensitiveCount == 0) return null;
            return "其中 " + sensitiveCount + " 个项目位于系统、程序或受保护目录。建议只处理你确认不再需要的文件。";
        }

        public static string Normalize(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return "";
            return value.Replace('\\', '/').Trim().TrimEnd('/').ToLowerInvariant();
        }

        public static bool IsUnderDirectory(string child, string parent)
        {
            return StartsWithPath(Normalize(child), Normalize(parent));
        }

        private static bool StartsWithPath(string child, string parent)
        {
            if (String.IsNullOrEmpty(parent)) return false;
            if (child.Equals(parent, StringComparison.OrdinalIgnoreCase)) return true;
            return child.StartsWith(parent.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
        }
    }
}
