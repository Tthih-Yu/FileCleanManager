using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CleanWin
{
    public enum FileGroup
    {
        Document,
        Media,
        Package,
        System,
        Other
    }

    public enum FileCategory
    {
        Pdf,
        Word,
        PowerPoint,
        Spreadsheet,
        Text,
        Markdown,
        Ebook,
        Image,
        Screenshot,
        Video,
        Audio,
        Recording,
        Archive,
        Apk,
        Data,
        Executable,
        Other
    }

    public enum CleanupType
    {
        RecycleBin,
        AppCache,
        CleanupRules,
        UninstalledAppResidue,
        EmptyDirectories,
        HardLinks,
        LargeFiles,
        LargeVideos,
        Duplicates,
        SimilarImages,
        LowResolutionImages,
        TempFiles,
        EmptyFiles,
        Screenshots,
        Installers,
        InstalledApks,
        OldApks,
        DuplicateApks,
        Archives,
        Downloads,
        OldDownloads,
        DirectoryUsage
    }

    public sealed class ScannedFile
    {
        public string Name;
        public string Path;
        public string Extension;
        public long SizeBytes;
        public long ModifiedAt;
        public FileCategory Category;
        public bool IsDirectory;

        public string SearchText
        {
            get { return ((Name ?? "") + " " + (Path ?? "") + " " + (Extension ?? "")).ToLowerInvariant(); }
        }
    }

    public sealed class RecycleEntry
    {
        public string Id;
        public string OriginalPath;
        public string TrashPath;
        public string Name;
        public string Extension;
        public long SizeBytes;
        public long DeletedAt;
        public FileCategory Category;
        public bool IsDirectory;

        public ScannedFile ToScannedFile()
        {
            return new ScannedFile
            {
                Name = Name,
                Path = TrashPath,
                Extension = Extension,
                SizeBytes = SizeBytes,
                ModifiedAt = DeletedAt,
                Category = Category,
                IsDirectory = IsDirectory
            };
        }
    }

    public sealed class CategorySummary
    {
        public FileCategory Category;
        public int FileCount;
        public long SizeBytes;
    }

    public sealed class CleanupSuggestion
    {
        public CleanupType Type;
        public string Title;
        public string Description;
        public List<ScannedFile> Files = new List<ScannedFile>();
        public List<ScannedFile> ActionFiles = new List<ScannedFile>();

        public int FileCount
        {
            get { return Files == null ? 0 : Files.Count; }
        }

        public long SizeBytes
        {
            get { return ActionFiles == null ? 0L : ActionFiles.Sum(f => f.SizeBytes); }
        }
    }

    public sealed class DeleteResult
    {
        public List<ScannedFile> DeletedFiles = new List<ScannedFile>();
        public List<ScannedFile> FailedFiles = new List<ScannedFile>();

        public long FreedBytes
        {
            get { return DeletedFiles.Sum(f => f.SizeBytes); }
        }
    }

    public sealed class FileOperationResult
    {
        public List<ScannedFile> CompletedFiles = new List<ScannedFile>();
        public List<ScannedFile> FailedFiles = new List<ScannedFile>();
    }

    public sealed class RecycleOperationResult
    {
        public List<RecycleEntry> CompletedEntries = new List<RecycleEntry>();
        public List<RecycleEntry> FailedEntries = new List<RecycleEntry>();
    }

    public sealed class DuplicateFileGroup
    {
        public string Signature;
        public ScannedFile KeepFile;
        public List<ScannedFile> Files = new List<ScannedFile>();

        public List<ScannedFile> RemovableFiles
        {
            get { return Files.Where(f => KeepFile == null || !String.Equals(f.Path, KeepFile.Path, StringComparison.OrdinalIgnoreCase)).ToList(); }
        }

        public long WastedBytes
        {
            get { return RemovableFiles.Sum(f => f.SizeBytes); }
        }
    }

    public sealed class ImageSimilarityGroup
    {
        public string Signature;
        public ScannedFile KeepFile;
        public List<ScannedFile> Files = new List<ScannedFile>();

        public List<ScannedFile> LowerQualityFiles
        {
            get { return Files.Where(f => KeepFile == null || !String.Equals(f.Path, KeepFile.Path, StringComparison.OrdinalIgnoreCase)).ToList(); }
        }

        public long ReclaimableBytes
        {
            get { return LowerQualityFiles.Sum(f => f.SizeBytes); }
        }
    }

    public sealed class ImageQualityInfo
    {
        public ScannedFile File;
        public int Width;
        public int Height;
        public ulong? PerceptualHash;

        public long Pixels
        {
            get { return (long)Width * (long)Height; }
        }
    }

    public sealed class ApkFileInfo
    {
        public ScannedFile File;
        public string PackageName;
        public string VersionName;
        public long? VersionCode;
        public long? InstalledVersionCode;

        public bool IsInstalled
        {
            get { return PackageName != null && InstalledVersionCode.HasValue; }
        }

        public bool IsOldVersion
        {
            get { return VersionCode.HasValue && InstalledVersionCode.HasValue && VersionCode.Value < InstalledVersionCode.Value; }
        }
    }

    public sealed class DirectoryStat
    {
        public string Path;
        public long SizeBytes;
        public int FileCount;
        public bool IsSensitive;
        public List<ScannedFile> Files = new List<ScannedFile>();
    }

    public sealed class InstalledSoftwareInfo
    {
        public string Name;
        public string Publisher;
        public string Version;
        public string InstallLocation;
        public string Source;
        public long SizeBytes;
        public int FileCount;
        public bool SizeEstimated;
        public List<ScannedFile> Files = new List<ScannedFile>();
    }

    public sealed class EnvironmentUsageInfo
    {
        public string Name;
        public string Kind;
        public string Path;
        public long SizeBytes;
        public int FileCount;
        public bool IsCache;
        public List<ScannedFile> Files = new List<ScannedFile>();
    }

    public sealed class AppCleanupGroup
    {
        public string AppName;
        public string PackageName;
        public List<ScannedFile> Files = new List<ScannedFile>();
        public bool IsSensitive;

        public int FileCount
        {
            get { return Files.Count; }
        }

        public long SizeBytes
        {
            get { return Files.Sum(f => f.SizeBytes); }
        }
    }

    public sealed class RuleMatchGroup
    {
        public string RuleId;
        public string Title;
        public string Description;
        public List<ScannedFile> Files = new List<ScannedFile>();
        public int RiskLevel;

        public int FileCount
        {
            get { return Files.Count; }
        }

        public long SizeBytes
        {
            get { return Files.Sum(f => f.SizeBytes); }
        }
    }

    public sealed class EmptyDirectoryInfo
    {
        public string Path;
        public long ModifiedAt;
        public bool IsSensitive;
    }

    public sealed class ResidualDirectoryInfo
    {
        public string Path;
        public string PackageName;
        public long SizeBytes;
        public int FileCount;
        public List<ScannedFile> Files = new List<ScannedFile>();
    }

    public sealed class HardLinkGroup
    {
        public ulong DeviceId;
        public ulong Inode;
        public List<ScannedFile> Files = new List<ScannedFile>();

        public int FileCount
        {
            get { return Files.Count; }
        }

        public long SizeBytes
        {
            get { return Files.Count == 0 ? 0L : Files.Max(f => f.SizeBytes); }
        }
    }

    public sealed class ScanProgress
    {
        public int FilesScanned;
        public int DirectoriesScanned;
        public string CurrentPath;
        public int Percent;
    }

    public sealed class ScanOptions
    {
        public bool ScanRootFiles = true;
        public List<string> IncludedDirectories = new List<string>();
        public List<string> SkippedDirectories = new List<string>();
        public HashSet<string> CustomExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool CustomExtensionsOnly;
        public bool ScanDuplicateFiles;
        public bool ScanImageQuality;
        public bool ScanHardLinks;
        public bool ScanAllFixedDrives;
    }

    public sealed class ScanReport
    {
        public List<ScannedFile> Files = new List<ScannedFile>();
        public List<CategorySummary> Summaries = new List<CategorySummary>();
        public List<CleanupSuggestion> CleanupSuggestions = new List<CleanupSuggestion>();
        public long TotalBytes;
        public int SkippedDirectories;
        public List<DuplicateFileGroup> DuplicateGroups = new List<DuplicateFileGroup>();
        public List<ImageSimilarityGroup> ImageSimilarityGroups = new List<ImageSimilarityGroup>();
        public List<ScannedFile> LowResolutionImages = new List<ScannedFile>();
        public List<ApkFileInfo> ApkFiles = new List<ApkFileInfo>();
        public List<DirectoryStat> DirectoryStats = new List<DirectoryStat>();
        public List<InstalledSoftwareInfo> InstalledSoftware = new List<InstalledSoftwareInfo>();
        public List<EnvironmentUsageInfo> EnvironmentUsages = new List<EnvironmentUsageInfo>();
        public List<AppCleanupGroup> AppCleanupGroups = new List<AppCleanupGroup>();
        public List<RuleMatchGroup> RuleMatchGroups = new List<RuleMatchGroup>();
        public List<EmptyDirectoryInfo> EmptyDirectories = new List<EmptyDirectoryInfo>();
        public List<ResidualDirectoryInfo> ResidualDirectories = new List<ResidualDirectoryInfo>();
        public List<HardLinkGroup> HardLinkGroups = new List<HardLinkGroup>();
        public List<RecycleEntry> RecycleEntries = new List<RecycleEntry>();
        public long ScannedAt = DateTimeOffset.Now.ToUnixTimeMillisecondsCompat();

        public int TotalFiles
        {
            get { return Files.Count; }
        }

        public static ScanReport Empty()
        {
            return new ScanReport();
        }
    }

    public static class FileCategoryInfo
    {
        private static readonly Dictionary<FileCategory, string> Titles = new Dictionary<FileCategory, string>();
        private static readonly Dictionary<FileCategory, FileGroup> Groups = new Dictionary<FileCategory, FileGroup>();
        private static readonly Dictionary<string, FileCategory> ExtensionMap = new Dictionary<string, FileCategory>(StringComparer.OrdinalIgnoreCase);

        static FileCategoryInfo()
        {
            Add(FileCategory.Pdf, "PDF", FileGroup.Document, "pdf", "xps", "oxps");
            Add(FileCategory.Word, "Word", FileGroup.Document, "doc", "docx", "dot", "dotx", "rtf", "odt", "wps", "pages");
            Add(FileCategory.PowerPoint, "PPT/演示", FileGroup.Document, "ppt", "pptx", "pps", "ppsx", "odp", "key");
            Add(FileCategory.Spreadsheet, "Excel/表格", FileGroup.Document, "xls", "xlsx", "csv", "tsv", "ods", "numbers", "et");
            Add(FileCategory.Text, "文本", FileGroup.Document, "txt", "text", "log", "ini", "conf", "cfg");
            Add(FileCategory.Markdown, "Markdown/笔记", FileGroup.Document, "md", "markdown", "note", "memo");
            Add(FileCategory.Ebook, "电子书", FileGroup.Document, "epub", "mobi", "azw", "azw3", "fb2", "chm");
            Add(FileCategory.Image, "图片", FileGroup.Media, "jpg", "jpeg", "png", "gif", "bmp", "tif", "tiff", "webp", "heic", "heif", "raw", "dng");
            Add(FileCategory.Screenshot, "截图", FileGroup.Media);
            Add(FileCategory.Video, "视频", FileGroup.Media, "mp4", "mkv", "avi", "mov", "wmv", "flv", "webm", "3gp", "m4v", "ts");
            Add(FileCategory.Audio, "音频", FileGroup.Media, "mp3", "aac", "flac", "wav", "ogg", "m4a", "opus", "wma", "amr");
            Add(FileCategory.Recording, "录音", FileGroup.Media);
            Add(FileCategory.Archive, "压缩包", FileGroup.Package, "zip", "rar", "7z", "tar", "gz", "bz2", "xz", "iso");
            Add(FileCategory.Apk, "Android 安装包", FileGroup.Package, "apk", "apks", "xapk");
            Add(FileCategory.Executable, "Windows 安装包/程序", FileGroup.Package, "exe", "msi", "msix", "appx", "bat", "cmd");
            Add(FileCategory.Data, "数据/备份", FileGroup.System, "json", "xml", "db", "sqlite", "sql", "bak", "backup");
            Add(FileCategory.Other, "其他", FileGroup.Other);
        }

        private static void Add(FileCategory category, string title, FileGroup group, params string[] extensions)
        {
            Titles[category] = title;
            Groups[category] = group;
            for (int i = 0; i < extensions.Length; i++)
            {
                ExtensionMap[extensions[i]] = category;
            }
        }

        public static string Title(FileCategory category)
        {
            string title;
            return Titles.TryGetValue(category, out title) ? title : category.ToString();
        }

        public static FileGroup Group(FileCategory category)
        {
            FileGroup group;
            return Groups.TryGetValue(category, out group) ? group : FileGroup.Other;
        }

        public static FileCategory FromExtension(string extension)
        {
            if (String.IsNullOrWhiteSpace(extension)) return FileCategory.Other;
            FileCategory category;
            return ExtensionMap.TryGetValue(extension.TrimStart('.'), out category) ? category : FileCategory.Other;
        }

        public static IEnumerable<FileCategory> AllCategories()
        {
            return Enum.GetValues(typeof(FileCategory)).Cast<FileCategory>();
        }
    }
}
