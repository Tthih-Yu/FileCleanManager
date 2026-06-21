using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace CleanWin
{
    public sealed class FileSystemScanner
    {
        private const int FingerprintBytes = 64 * 1024;
        private const int MaxSimilarityImages = 600;

        private readonly HashSet<string> _tempExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "tmp", "temp", "log", "bak", "old", "part", "crdownload", "download"
        };

        private readonly HashSet<string> _ignoredDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$recycle.bin", "system volume information", "windows", "program files", "program files (x86)"
        };

        private readonly Dictionary<string, string> _partialHashCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _fullHashCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ImageQualityInfo> _imageQualityCache = new Dictionary<string, ImageQualityInfo>(StringComparer.OrdinalIgnoreCase);

        public string AppDataDirectory { get; private set; }
        public string RecycleDirectory { get; private set; }
        public string RecycleIndexFile { get; private set; }
        public string ScanCacheFile { get; private set; }

        public FileSystemScanner()
        {
            AppDataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CleanWin");
            RecycleDirectory = Path.Combine(AppDataDirectory, "recycle_bin");
            RecycleIndexFile = Path.Combine(AppDataDirectory, "recycle_bin.tsv");
            ScanCacheFile = Path.Combine(AppDataDirectory, "scan_cache.tsv");
            Directory.CreateDirectory(AppDataDirectory);
            Directory.CreateDirectory(RecycleDirectory);
        }

        public static List<string> DefaultRoots()
        {
            List<string> roots = new List<string>();
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddIfExists(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
            return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void AddIfExists(List<string> roots, string path)
        {
            if (!String.IsNullOrWhiteSpace(path) && Directory.Exists(path)) roots.Add(path);
        }

        public ScanReport Scan(ScanOptions options, Action<ScanProgress> onProgress)
        {
            List<ScannedFile> scanned = new List<ScannedFile>();
            int skipped = 0;
            int directoriesScanned = 0;
            List<string> roots = ScanRoots(options, ref skipped);

            for (int i = 0; i < roots.Count; i++)
            {
                WalkDirectory(
                    new DirectoryInfo(roots[i]),
                    roots[i],
                    options,
                    scanned,
                    ref skipped,
                    ref directoriesScanned,
                    onProgress);
            }

            ScanReport report = CreateReport(scanned, skipped, options, onProgress);
            if (onProgress != null)
            {
                onProgress(new ScanProgress
                {
                    FilesScanned = scanned.Count,
                    DirectoriesScanned = directoriesScanned,
                    CurrentPath = "完成",
                    Percent = 100
                });
            }
            SaveScanCache(report);
            return report;
        }

        public ScanReport CreateReport(List<ScannedFile> files, int skippedDirectories, ScanOptions options, Action<ScanProgress> onProgress)
        {
            List<ScannedFile> sortedFiles = files
                .Where(f => f.SizeBytes >= 0L)
                .OrderByDescending(f => f.SizeBytes)
                .ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            List<CategorySummary> summaries = BuildSummaries(sortedFiles);
            long totalBytes = sortedFiles.Sum(f => f.SizeBytes);

            ReportStage(onProgress, sortedFiles.Count, "整理分类", 86);
            List<DuplicateFileGroup> duplicateGroups = options.ScanDuplicateFiles
                ? BuildDuplicateGroups(sortedFiles, onProgress)
                : new List<DuplicateFileGroup>();
            List<ImageQualityInfo> imageQuality = options.ScanImageQuality
                ? BuildImageQuality(sortedFiles, onProgress)
                : new List<ImageQualityInfo>();
            List<ImageSimilarityGroup> imageSimilarityGroups = options.ScanImageQuality
                ? BuildImageSimilarityGroups(imageQuality)
                : new List<ImageSimilarityGroup>();
            List<ScannedFile> lowResolutionImages = options.ScanImageQuality
                ? BuildLowResolutionImages(imageQuality, imageSimilarityGroups)
                : new List<ScannedFile>();

            ReportStage(onProgress, sortedFiles.Count, "统计目录和清理建议", 94);
            List<ApkFileInfo> apkFiles = BuildApkInfo(sortedFiles);
            List<DirectoryStat> directoryStats = BuildDirectoryStats(sortedFiles);
            List<InstalledSoftwareInfo> installedSoftware = BuildInstalledSoftware(sortedFiles, directoryStats);
            List<EnvironmentUsageInfo> environmentUsages = BuildEnvironmentUsages(sortedFiles, directoryStats);
            List<AppCleanupGroup> appCleanupGroups = BuildAppCleanupGroups(sortedFiles);
            List<RuleMatchGroup> ruleMatchGroups = BuildRuleMatchGroups(sortedFiles);
            List<EmptyDirectoryInfo> emptyDirectories = BuildEmptyDirectories(options);
            List<ResidualDirectoryInfo> residualDirectories = BuildResidualDirectories(directoryStats);
            List<HardLinkGroup> hardLinkGroups = options.ScanHardLinks
                ? BuildHardLinkGroups(sortedFiles)
                : new List<HardLinkGroup>();
            List<RecycleEntry> recycleEntries = RecycleEntries();

            ScanReport report = new ScanReport
            {
                Files = sortedFiles,
                Summaries = summaries,
                TotalBytes = totalBytes,
                SkippedDirectories = skippedDirectories,
                DuplicateGroups = duplicateGroups,
                ImageSimilarityGroups = imageSimilarityGroups,
                LowResolutionImages = lowResolutionImages,
                ApkFiles = apkFiles,
                DirectoryStats = directoryStats,
                InstalledSoftware = installedSoftware,
                EnvironmentUsages = environmentUsages,
                AppCleanupGroups = appCleanupGroups,
                RuleMatchGroups = ruleMatchGroups,
                EmptyDirectories = emptyDirectories,
                ResidualDirectories = residualDirectories,
                HardLinkGroups = hardLinkGroups,
                RecycleEntries = recycleEntries,
                ScannedAt = DateTimeOffset.Now.ToUnixTimeMillisecondsCompat()
            };
            report.CleanupSuggestions = BuildCleanupSuggestions(report);
            return report;
        }

        private List<string> ScanRoots(ScanOptions options, ref int skipped)
        {
            List<string> roots = new List<string>();
            if (options.ScanAllFixedDrives)
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                        {
                            roots.Add(drive.RootDirectory.FullName);
                        }
                    }
                    catch
                    {
                        skipped++;
                    }
                }
            }

            if (options.IncludedDirectories.Count > 0)
            {
                roots.AddRange(options.IncludedDirectories);
            }

            if (roots.Count == 0)
            {
                roots.AddRange(DefaultRoots());
            }

            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < roots.Count; i++)
            {
                string root = roots[i];
                if (String.IsNullOrWhiteSpace(root)) continue;
                try
                {
                    string full = Path.GetFullPath(root);
                    if (Directory.Exists(full) && seen.Add(full.TrimEnd('\\')))
                    {
                        result.Add(full);
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch
                {
                    skipped++;
                }
            }
            return result;
        }

        private sealed class DirFrame
        {
            public DirectoryInfo Directory;
            public string Root;
        }

        private void WalkDirectory(
            DirectoryInfo start,
            string root,
            ScanOptions options,
            List<ScannedFile> output,
            ref int skipped,
            ref int directoriesScanned,
            Action<ScanProgress> onProgress)
        {
            Stack<DirFrame> stack = new Stack<DirFrame>();
            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            stack.Push(new DirFrame { Directory = start, Root = root });

            while (stack.Count > 0)
            {
                DirFrame frame = stack.Pop();
                DirectoryInfo directory = frame.Directory;
                string fullName;
                try
                {
                    fullName = directory.FullName;
                }
                catch
                {
                    skipped++;
                    continue;
                }

                string normalized = WindowsStorageSafety.Normalize(fullName);
                if (!visited.Add(normalized) || ShouldSkipDirectory(directory, options, frame.Root))
                {
                    continue;
                }

                directoriesScanned++;
                if (directoriesScanned == 1 || directoriesScanned % 16 == 0)
                {
                    NotifyProgress(output.Count, directoriesScanned, fullName, 0, onProgress);
                }

                IEnumerable<FileSystemInfo> children;
                try
                {
                    children = directory.EnumerateFileSystemInfos();
                }
                catch
                {
                    skipped++;
                    continue;
                }

                foreach (FileSystemInfo child in children)
                {
                    try
                    {
                        if ((child.Attributes & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint)
                        {
                            continue;
                        }

                        DirectoryInfo childDir = child as DirectoryInfo;
                        if (childDir != null)
                        {
                            stack.Push(new DirFrame { Directory = childDir, Root = frame.Root });
                            continue;
                        }

                        FileInfo fileInfo = child as FileInfo;
                        if (fileInfo == null) continue;
                        if (!options.ScanRootFiles && SamePath(directory.FullName, frame.Root)) continue;
                        ScannedFile scanned = ToScannedFile(fileInfo);
                        if (scanned != null && Accepts(options, scanned.Extension))
                        {
                            output.Add(scanned);
                            if (output.Count % 128 == 0)
                            {
                                NotifyProgress(output.Count, directoriesScanned, scanned.Path, 0, onProgress);
                            }
                        }
                    }
                    catch
                    {
                        skipped++;
                    }
                }
            }
        }

        private bool ShouldSkipDirectory(DirectoryInfo directory, ScanOptions options, string root)
        {
            string path = WindowsStorageSafety.Normalize(directory.FullName);
            string recycle = WindowsStorageSafety.Normalize(RecycleDirectory);
            if (WindowsStorageSafety.IsUnderDirectory(path, recycle)) return true;

            string name = directory.Name;
            if (_ignoredDirectoryNames.Contains(name) && !SamePath(directory.FullName, root)) return true;
            if (IsProtectedSystemDirectory(directory.FullName) && !SamePath(directory.FullName, root)) return true;

            for (int i = 0; i < options.SkippedDirectories.Count; i++)
            {
                if (MatchesSkippedDirectory(path, name, options.SkippedDirectories[i])) return true;
            }
            return false;
        }

        private bool IsProtectedSystemDirectory(string path)
        {
            string normalized = WindowsStorageSafety.Normalize(path);
            string windows = WindowsStorageSafety.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            string pf = WindowsStorageSafety.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            string pfx86 = WindowsStorageSafety.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            if (WindowsStorageSafety.IsUnderDirectory(normalized, windows)) return true;
            if (WindowsStorageSafety.IsUnderDirectory(normalized, pf)) return true;
            if (!String.IsNullOrEmpty(pfx86) && WindowsStorageSafety.IsUnderDirectory(normalized, pfx86)) return true;
            if (normalized.Contains("/system volume information")) return true;
            return false;
        }

        private bool MatchesSkippedDirectory(string path, string directoryName, string rule)
        {
            string normalizedRule = WindowsStorageSafety.Normalize(rule);
            if (String.IsNullOrWhiteSpace(normalizedRule)) return false;
            string normalizedName = (directoryName ?? "").ToLowerInvariant();
            if (normalizedRule.IndexOf('/') >= 0)
            {
                return path.Equals(normalizedRule, StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith("/" + normalizedRule, StringComparison.OrdinalIgnoreCase) ||
                    path.IndexOf("/" + normalizedRule + "/", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            return normalizedName.Equals(normalizedRule, StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith("/" + normalizedRule, StringComparison.OrdinalIgnoreCase) ||
                path.IndexOf("/" + normalizedRule + "/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool SamePath(string left, string right)
        {
            try
            {
                return String.Equals(
                    Path.GetFullPath(left).TrimEnd('\\'),
                    Path.GetFullPath(right).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return String.Equals(left, right, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static bool Accepts(ScanOptions options, string extension)
        {
            return !options.CustomExtensionsOnly || options.CustomExtensions.Contains(extension ?? "");
        }

        private ScannedFile ToScannedFile(FileInfo file)
        {
            string name = file.Name;
            if (String.IsNullOrWhiteSpace(name)) return null;
            string extension = Formatters.CleanExtension(file.Extension);
            return new ScannedFile
            {
                Name = name,
                Path = file.FullName,
                Extension = extension,
                SizeBytes = Math.Max(file.Length, 0L),
                ModifiedAt = file.LastWriteTime.ToUnixMilliseconds(),
                Category = CategoryFor(file.FullName, name, extension),
                IsDirectory = false
            };
        }

        public ScannedFile InspectFile(string path)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
                return ToScannedFile(new FileInfo(path));
            }
            catch
            {
                return null;
            }
        }

        private ScannedFile ToScannedFile(EmptyDirectoryInfo directoryInfo)
        {
            DirectoryInfo dir = new DirectoryInfo(directoryInfo.Path);
            return new ScannedFile
            {
                Name = String.IsNullOrWhiteSpace(dir.Name) ? directoryInfo.Path : dir.Name,
                Path = directoryInfo.Path,
                Extension = "",
                SizeBytes = 0L,
                ModifiedAt = directoryInfo.ModifiedAt,
                Category = FileCategory.Other,
                IsDirectory = true
            };
        }

        private FileCategory CategoryFor(string path, string name, string extension)
        {
            FileCategory baseCategory = FileCategoryInfo.FromExtension(extension);
            string normalizedPath = path.Replace('\\', '/');
            if (baseCategory == FileCategory.Image && IsScreenshotPath(normalizedPath, name)) return FileCategory.Screenshot;
            if (baseCategory == FileCategory.Audio && IsRecordingPath(normalizedPath, name)) return FileCategory.Recording;
            return baseCategory;
        }

        private bool IsScreenshotPath(string path, string name)
        {
            return path.IndexOf("/Screenshots/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Screen Captures/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("screenshot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("screen_shot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("屏幕截图", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool IsRecordingPath(string path, string name)
        {
            return path.IndexOf("/Recordings/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Recorder/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("record", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("录音", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void NotifyProgress(int files, int dirs, string path, int percent, Action<ScanProgress> onProgress)
        {
            if (onProgress == null) return;
            onProgress(new ScanProgress
            {
                FilesScanned = files,
                DirectoriesScanned = dirs,
                CurrentPath = path,
                Percent = percent
            });
        }

        private void ReportStage(Action<ScanProgress> onProgress, int files, string label, int percent)
        {
            if (onProgress == null) return;
            onProgress(new ScanProgress
            {
                FilesScanned = files,
                DirectoriesScanned = 0,
                CurrentPath = label,
                Percent = percent
            });
        }

        private List<CategorySummary> BuildSummaries(List<ScannedFile> files)
        {
            return FileCategoryInfo.AllCategories()
                .Select(c => new CategorySummary
                {
                    Category = c,
                    FileCount = files.Count(f => f.Category == c),
                    SizeBytes = files.Where(f => f.Category == c).Sum(f => f.SizeBytes)
                })
                .OrderByDescending(s => s.FileCount > 0 ? 1 : 0)
                .ThenBy(s => FileCategoryInfo.Group(s.Category))
                .ThenBy(s => s.Category)
                .ToList();
        }

        private List<DuplicateFileGroup> BuildDuplicateGroups(List<ScannedFile> files, Action<ScanProgress> onProgress)
        {
            Dictionary<long, List<ScannedFile>> bySize = new Dictionary<long, List<ScannedFile>>();
            foreach (ScannedFile file in files)
            {
                if (file.SizeBytes <= 0L || file.IsDirectory) continue;
                List<ScannedFile> list;
                if (!bySize.TryGetValue(file.SizeBytes, out list))
                {
                    list = new List<ScannedFile>();
                    bySize[file.SizeBytes] = list;
                }
                list.Add(file);
            }

            Dictionary<string, List<ScannedFile>> byFingerprint = new Dictionary<string, List<ScannedFile>>(StringComparer.OrdinalIgnoreCase);
            int processed = 0;
            foreach (List<ScannedFile> sameSizeFiles in bySize.Values)
            {
                if (sameSizeFiles.Count <= 1) continue;
                foreach (ScannedFile file in sameSizeFiles)
                {
                    string fingerprint = PartialHashFile(file);
                    if (fingerprint == null) continue;
                    string key = file.SizeBytes.ToString() + ":" + fingerprint;
                    List<ScannedFile> group;
                    if (!byFingerprint.TryGetValue(key, out group))
                    {
                        group = new List<ScannedFile>();
                        byFingerprint[key] = group;
                    }
                    group.Add(file);
                    processed++;
                    if (processed % 50 == 0) ReportStage(onProgress, processed, "计算重复文件指纹", 89);
                }
            }

            Dictionary<string, List<ScannedFile>> byHash = new Dictionary<string, List<ScannedFile>>(StringComparer.OrdinalIgnoreCase);
            foreach (List<ScannedFile> sameFingerprintFiles in byFingerprint.Values)
            {
                if (sameFingerprintFiles.Count <= 1) continue;
                foreach (ScannedFile file in sameFingerprintFiles)
                {
                    string hash = HashFile(file);
                    if (hash == null) continue;
                    List<ScannedFile> group;
                    if (!byHash.TryGetValue(hash, out group))
                    {
                        group = new List<ScannedFile>();
                        byHash[hash] = group;
                    }
                    group.Add(file);
                }
            }

            return byHash
                .Where(pair => pair.Value.Count > 1)
                .Select(pair => new DuplicateFileGroup
                {
                    Signature = pair.Key,
                    KeepFile = ChooseKeepFile(pair.Value),
                    Files = pair.Value.OrderByDescending(f => f.ModifiedAt).ToList()
                })
                .Where(g => g.RemovableFiles.Count > 0)
                .OrderByDescending(g => g.WastedBytes)
                .ToList();
        }

        private List<ImageQualityInfo> BuildImageQuality(List<ScannedFile> files, Action<ScanProgress> onProgress)
        {
            List<ImageQualityInfo> result = new List<ImageQualityInfo>();
            foreach (ScannedFile file in files)
            {
                if (file.Category != FileCategory.Image && file.Category != FileCategory.Screenshot) continue;
                ImageQualityInfo info = ReadImageQuality(file);
                if (info != null) result.Add(info);
                if (result.Count % 25 == 0) ReportStage(onProgress, result.Count, "分析图片质量", 93);
                if (result.Count >= MaxSimilarityImages) break;
            }
            return result;
        }

        private List<ImageSimilarityGroup> BuildImageSimilarityGroups(List<ImageQualityInfo> images)
        {
            List<ImageQualityInfo> remaining = images.Where(i => i.PerceptualHash.HasValue).ToList();
            List<ImageSimilarityGroup> groups = new List<ImageSimilarityGroup>();
            while (remaining.Count > 0)
            {
                ImageQualityInfo seed = remaining[0];
                remaining.RemoveAt(0);
                List<ImageQualityInfo> similar = new List<ImageQualityInfo> { seed };
                for (int i = remaining.Count - 1; i >= 0; i--)
                {
                    ImageQualityInfo candidate = remaining[i];
                    int distance = HammingDistance(seed.PerceptualHash.Value, candidate.PerceptualHash.Value);
                    if (distance <= 6)
                    {
                        similar.Add(candidate);
                        remaining.RemoveAt(i);
                    }
                }
                if (similar.Count > 1)
                {
                    ImageQualityInfo keep = similar.OrderByDescending(i => i.Pixels).ThenBy(i => i.File.SizeBytes).First();
                    groups.Add(new ImageSimilarityGroup
                    {
                        Signature = seed.PerceptualHash.Value.ToString(),
                        KeepFile = keep.File,
                        Files = similar.Select(i => i.File).OrderByDescending(f => f.SizeBytes).ToList()
                    });
                }
            }
            return groups.OrderByDescending(g => g.ReclaimableBytes).ToList();
        }

        private List<ScannedFile> BuildLowResolutionImages(List<ImageQualityInfo> images, List<ImageSimilarityGroup> groups)
        {
            List<ScannedFile> low = images.Where(i => i.Pixels > 0L && i.Pixels < 1000000L).Select(i => i.File).ToList();
            low.AddRange(groups.SelectMany(g => g.LowerQualityFiles));
            return low.GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderByDescending(f => f.SizeBytes).ToList();
        }

        private List<ApkFileInfo> BuildApkInfo(List<ScannedFile> files)
        {
            return files.Where(f => f.Category == FileCategory.Apk)
                .Select(f => new ApkFileInfo
                {
                    File = f,
                    PackageName = GuessPackageNameFromApkName(f.Name),
                    VersionName = GuessVersionFromName(f.Name),
                    VersionCode = null,
                    InstalledVersionCode = null
                })
                .OrderByDescending(a => a.File.SizeBytes)
                .ToList();
        }

        private string GuessPackageNameFromApkName(string name)
        {
            if (String.IsNullOrEmpty(name)) return null;
            string without = Path.GetFileNameWithoutExtension(name);
            string[] parts = without.Split(new[] { '-', '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.Count(ch => ch == '.') >= 1 && p.Length >= 5 && p.Length <= 80) return p;
            }
            return null;
        }

        private string GuessVersionFromName(string name)
        {
            if (String.IsNullOrEmpty(name)) return null;
            string without = Path.GetFileNameWithoutExtension(name);
            string[] parts = without.Split(new[] { '-', '_', ' ', 'v', 'V' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.Count(ch => ch == '.') >= 1 && p.Any(Char.IsDigit) && p.Length <= 30) return p;
            }
            return null;
        }

        private sealed class MutableDirectoryStat
        {
            public long SizeBytes;
            public int FileCount;
            public List<ScannedFile> Files = new List<ScannedFile>();
        }

        private List<DirectoryStat> BuildDirectoryStats(List<ScannedFile> files)
        {
            Dictionary<string, MutableDirectoryStat> stats = new Dictionary<string, MutableDirectoryStat>(StringComparer.OrdinalIgnoreCase);
            foreach (ScannedFile file in files)
            {
                if (file.IsDirectory) continue;
                string current = "";
                try
                {
                    current = Path.GetDirectoryName(file.Path);
                }
                catch
                {
                    continue;
                }
                while (!String.IsNullOrWhiteSpace(current))
                {
                    MutableDirectoryStat stat;
                    if (!stats.TryGetValue(current, out stat))
                    {
                        stat = new MutableDirectoryStat();
                        stats[current] = stat;
                    }
                    stat.SizeBytes += file.SizeBytes;
                    stat.FileCount += 1;
                    if (stat.Files.Count < 120) stat.Files.Add(file);
                    DirectoryInfo parent = null;
                    try
                    {
                        parent = Directory.GetParent(current);
                    }
                    catch
                    {
                        parent = null;
                    }
                    if (parent == null) break;
                    current = parent.FullName;
                }
            }
            return stats.Select(pair => new DirectoryStat
                {
                    Path = pair.Key,
                    SizeBytes = pair.Value.SizeBytes,
                    FileCount = pair.Value.FileCount,
                    IsSensitive = WindowsStorageSafety.IsSensitivePath(pair.Key),
                    Files = pair.Value.Files.OrderByDescending(f => f.SizeBytes).ToList()
                })
                .Where(s => s.SizeBytes > 0L)
                .OrderByDescending(s => s.SizeBytes)
                .Take(2000)
                .ToList();
        }

        private List<InstalledSoftwareInfo> BuildInstalledSoftware(List<ScannedFile> files, List<DirectoryStat> directoryStats)
        {
            List<InstalledSoftwareInfo> registryApps = ReadInstalledSoftwareFromRegistry();
            Dictionary<string, DirectoryStat> statByPath = directoryStats
                .GroupBy(d => NormalizeFullPath(d.Path), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (InstalledSoftwareInfo app in registryApps)
            {
                string location = NormalizeInstallLocation(app.InstallLocation);
                app.InstallLocation = location;
                if (String.IsNullOrWhiteSpace(location)) continue;

                DirectoryStat exact;
                if (statByPath.TryGetValue(NormalizeFullPath(location), out exact))
                {
                    app.SizeBytes = exact.SizeBytes;
                    app.FileCount = exact.FileCount;
                    app.Files = exact.Files;
                    app.SizeEstimated = false;
                    continue;
                }

                DirectoryStat child = directoryStats
                    .Where(d => IsUnderPath(d.Path, location))
                    .OrderByDescending(d => d.SizeBytes)
                    .FirstOrDefault();
                if (child != null)
                {
                    app.SizeBytes = Math.Max(app.SizeBytes, child.SizeBytes);
                    app.FileCount = child.FileCount;
                    app.Files = child.Files;
                    app.SizeEstimated = app.SizeBytes != child.SizeBytes;
                }
            }

            return registryApps
                .Where(a => !String.IsNullOrWhiteSpace(a.Name))
                .GroupBy(a => (a.Name + "|" + a.InstallLocation).ToLowerInvariant())
                .Select(g => g.OrderByDescending(a => a.SizeBytes).First())
                .OrderByDescending(a => a.SizeBytes)
                .ThenBy(a => a.Name)
                .Take(500)
                .ToList();
        }

        private List<InstalledSoftwareInfo> ReadInstalledSoftwareFromRegistry()
        {
            List<InstalledSoftwareInfo> result = new List<InstalledSoftwareInfo>();
            ReadInstalledSoftwareKey(result, Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKLM");
            ReadInstalledSoftwareKey(result, Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKCU");
            ReadInstalledSoftwareKey(result, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "HKLM 32-bit");
            return result;
        }

        private void ReadInstalledSoftwareKey(List<InstalledSoftwareInfo> result, RegistryKey hive, string path, string source)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(path))
                {
                    if (key == null) return;
                    foreach (string subName in key.GetSubKeyNames())
                    {
                        using (RegistryKey sub = key.OpenSubKey(subName))
                        {
                            if (sub == null) continue;
                            string name = RegistryString(sub, "DisplayName");
                            if (String.IsNullOrWhiteSpace(name)) continue;
                            if (String.Equals(RegistryString(sub, "SystemComponent"), "1", StringComparison.OrdinalIgnoreCase)) continue;

                            string installLocation = RegistryString(sub, "InstallLocation");
                            if (String.IsNullOrWhiteSpace(installLocation))
                            {
                                installLocation = DirectoryFromCommand(RegistryString(sub, "DisplayIcon"));
                            }
                            if (String.IsNullOrWhiteSpace(installLocation))
                            {
                                installLocation = DirectoryFromCommand(RegistryString(sub, "UninstallString"));
                            }

                            long estimated = RegistryEstimatedSizeBytes(sub);
                            result.Add(new InstalledSoftwareInfo
                            {
                                Name = name,
                                Publisher = RegistryString(sub, "Publisher"),
                                Version = RegistryString(sub, "DisplayVersion"),
                                InstallLocation = installLocation,
                                Source = source,
                                SizeBytes = estimated,
                                FileCount = 0,
                                SizeEstimated = estimated > 0
                            });
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private string RegistryString(RegistryKey key, string name)
        {
            object value = key.GetValue(name);
            return value == null ? "" : value.ToString().Trim();
        }

        private long RegistryEstimatedSizeBytes(RegistryKey key)
        {
            object value = key.GetValue("EstimatedSize");
            if (value == null) return 0L;
            long kb;
            return Int64.TryParse(value.ToString(), out kb) ? kb * 1024L : 0L;
        }

        private string DirectoryFromCommand(string command)
        {
            if (String.IsNullOrWhiteSpace(command)) return "";
            string text = command.Trim();
            if (text.StartsWith("\""))
            {
                int end = text.IndexOf('"', 1);
                if (end > 1) text = text.Substring(1, end - 1);
            }
            else
            {
                int exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exe > 0) text = text.Substring(0, exe + 4);
                else text = text.Split(' ').FirstOrDefault() ?? "";
            }
            text = text.Trim().Trim('"').TrimEnd(',');
            try
            {
                if (File.Exists(text)) return Path.GetDirectoryName(text);
                if (Directory.Exists(text)) return text;
            }
            catch
            {
            }
            return "";
        }

        private string NormalizeInstallLocation(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return "";
            string path = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
            try
            {
                if (File.Exists(path)) path = Path.GetDirectoryName(path);
                if (Directory.Exists(path)) return Path.GetFullPath(path).TrimEnd('\\');
            }
            catch
            {
            }
            return path.TrimEnd('\\');
        }

        private List<EnvironmentUsageInfo> BuildEnvironmentUsages(List<ScannedFile> files, List<DirectoryStat> directoryStats)
        {
            Dictionary<string, EnvironmentUsageInfo> found = new Dictionary<string, EnvironmentUsageInfo>(StringComparer.OrdinalIgnoreCase);

            foreach (DirectoryStat stat in directoryStats)
            {
                EnvironmentUsageInfo info = ClassifyEnvironmentDirectory(stat);
                if (info != null)
                {
                    found[NormalizeFullPath(info.Path)] = info;
                }
            }

            AddKnownEnvironmentRoots(found, directoryStats);

            return found.Values
                .Where(e => e.SizeBytes > 0 || Directory.Exists(e.Path))
                .OrderByDescending(e => e.SizeBytes)
                .ThenBy(e => e.Kind)
                .ThenBy(e => e.Name)
                .Take(500)
                .ToList();
        }

        private EnvironmentUsageInfo ClassifyEnvironmentDirectory(DirectoryStat stat)
        {
            string path = stat.Path ?? "";
            string normalized = path.Replace('\\', '/').ToLowerInvariant();
            string name = "";
            try { name = new DirectoryInfo(path).Name; } catch { name = path; }
            string lowerName = (name ?? "").ToLowerInvariant();
            string kind = null;
            bool cache = false;

            if (normalized.Contains("/anaconda") || normalized.Contains("/miniconda") || normalized.Contains("/conda/envs/") || normalized.EndsWith("/envs") || normalized.Contains("/.conda/envs/"))
            {
                kind = normalized.Contains("/pkgs") ? "Conda package cache" : "Conda environment";
                cache = normalized.Contains("/pkgs");
            }
            else if (lowerName == "venv" || lowerName == ".venv" || lowerName == "env" || lowerName == ".env" || normalized.Contains("/virtualenvs/"))
            {
                kind = "Python virtual environment";
            }
            else if (lowerName == "node_modules")
            {
                kind = "Node.js dependencies";
            }
            else if (normalized.Contains("/appdata/local/pip/cache") || normalized.Contains("/.cache/pip"))
            {
                kind = "pip cache";
                cache = true;
            }
            else if (normalized.Contains("/appdata/roaming/npm-cache") || normalized.Contains("/appdata/local/npm-cache"))
            {
                kind = "npm cache";
                cache = true;
            }
            else if (normalized.Contains("/.gradle/caches") || normalized.Contains("/gradle/caches"))
            {
                kind = "Gradle cache";
                cache = true;
            }
            else if (normalized.Contains("/.m2/repository"))
            {
                kind = "Maven repository";
                cache = true;
            }
            else if (normalized.Contains("/.cargo/registry") || normalized.Contains("/.cargo/git"))
            {
                kind = "Cargo cache";
                cache = true;
            }
            else if (normalized.Contains("/appdata/roaming/code/") || normalized.Contains("/appdata/roaming/code - insiders/"))
            {
                kind = "VS Code data";
            }
            else if (normalized.Contains("/appdata/local/jetbrains/") || normalized.Contains("/appdata/roaming/jetbrains/"))
            {
                kind = "JetBrains data/cache";
                cache = true;
            }
            else if (normalized.Contains("/appdata/local/android/sdk") || normalized.Contains("/android/sdk"))
            {
                kind = "Android SDK";
            }
            else if (normalized.Contains("/appdata/local/docker") || normalized.Contains("/appdata/roaming/docker"))
            {
                kind = "Docker data";
            }

            if (kind == null) return null;
            return new EnvironmentUsageInfo
            {
                Name = String.IsNullOrWhiteSpace(name) ? kind : name,
                Kind = kind,
                Path = path,
                SizeBytes = stat.SizeBytes,
                FileCount = stat.FileCount,
                IsCache = cache,
                Files = stat.Files
            };
        }

        private void AddKnownEnvironmentRoots(Dictionary<string, EnvironmentUsageInfo> found, List<DirectoryStat> directoryStats)
        {
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string[] candidates =
            {
                Path.Combine(user, ".conda", "envs"),
                Path.Combine(user, "miniconda3", "envs"),
                Path.Combine(user, "anaconda3", "envs"),
                Path.Combine(local, "conda", "conda", "envs"),
                Path.Combine(local, "pip", "Cache"),
                Path.Combine(roaming, "npm-cache"),
                Path.Combine(user, ".gradle", "caches"),
                Path.Combine(user, ".m2", "repository"),
                Path.Combine(user, ".cargo", "registry"),
                Path.Combine(roaming, "Code"),
                Path.Combine(local, "JetBrains"),
                Path.Combine(local, "Android", "Sdk"),
                Path.Combine(local, "Docker")
            };

            foreach (string candidate in candidates)
            {
                if (String.IsNullOrWhiteSpace(candidate) || !Directory.Exists(candidate)) continue;
                string key = NormalizeFullPath(candidate);
                if (found.ContainsKey(key)) continue;
                DirectoryStat stat = directoryStats.FirstOrDefault(d => String.Equals(NormalizeFullPath(d.Path), key, StringComparison.OrdinalIgnoreCase));
                found[key] = new EnvironmentUsageInfo
                {
                    Name = new DirectoryInfo(candidate).Name,
                    Kind = KnownEnvironmentKind(candidate),
                    Path = candidate,
                    SizeBytes = stat == null ? 0L : stat.SizeBytes,
                    FileCount = stat == null ? 0 : stat.FileCount,
                    IsCache = KnownEnvironmentKind(candidate).IndexOf("cache", StringComparison.OrdinalIgnoreCase) >= 0,
                    Files = stat == null ? new List<ScannedFile>() : stat.Files
                };
            }
        }

        private string KnownEnvironmentKind(string path)
        {
            string normalized = path.Replace('\\', '/').ToLowerInvariant();
            if (normalized.Contains("conda")) return "Conda environment root";
            if (normalized.Contains("pip")) return "pip cache";
            if (normalized.Contains("npm")) return "npm cache";
            if (normalized.Contains(".gradle")) return "Gradle cache";
            if (normalized.Contains(".m2")) return "Maven repository";
            if (normalized.Contains(".cargo")) return "Cargo cache";
            if (normalized.Contains("jetbrains")) return "JetBrains data/cache";
            if (normalized.Contains("android")) return "Android SDK";
            if (normalized.Contains("docker")) return "Docker data";
            return "Development data";
        }

        private string NormalizeFullPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return "";
            try { return Path.GetFullPath(path).TrimEnd('\\'); } catch { return path.TrimEnd('\\'); }
        }

        private bool IsUnderPath(string child, string parent)
        {
            if (String.IsNullOrWhiteSpace(child) || String.IsNullOrWhiteSpace(parent)) return false;
            string c = NormalizeFullPath(child);
            string p = NormalizeFullPath(parent);
            return c.Equals(p, StringComparison.OrdinalIgnoreCase) ||
                c.StartsWith(p.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private List<AppCleanupGroup> BuildAppCleanupGroups(List<ScannedFile> files)
        {
            Dictionary<string, List<ScannedFile>> groups = new Dictionary<string, List<ScannedFile>>(StringComparer.OrdinalIgnoreCase);
            foreach (ScannedFile file in files)
            {
                if (!IsAppCleanupCandidate(file)) continue;
                string app = AppNameFromPath(file.Path);
                if (String.IsNullOrWhiteSpace(app)) app = "可重建缓存";
                List<ScannedFile> list;
                if (!groups.TryGetValue(app, out list))
                {
                    list = new List<ScannedFile>();
                    groups[app] = list;
                }
                list.Add(file);
            }
            return groups.Select(pair => new AppCleanupGroup
                {
                    AppName = pair.Key,
                    PackageName = pair.Key,
                    Files = pair.Value.OrderByDescending(f => f.SizeBytes).ToList(),
                    IsSensitive = pair.Value.Any(f => WindowsStorageSafety.IsSensitivePath(f.Path))
                })
                .Where(g => g.Files.Count > 0)
                .OrderByDescending(g => g.SizeBytes)
                .Take(60)
                .ToList();
        }

        private List<RuleMatchGroup> BuildRuleMatchGroups(List<ScannedFile> files)
        {
            return CleanupRuleLibrary.DefaultRules.Select(rule =>
                {
                    List<ScannedFile> matched = files.Where(rule.Matches)
                        .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                        .Select(g => g.First())
                        .OrderByDescending(f => f.SizeBytes)
                        .ToList();
                    if (matched.Count == 0) return null;
                    return new RuleMatchGroup
                    {
                        RuleId = rule.Id,
                        Title = rule.Title,
                        Description = rule.Description,
                        RiskLevel = rule.RiskLevel,
                        Files = matched
                    };
                })
                .Where(g => g != null)
                .OrderByDescending(g => g.SizeBytes)
                .ToList();
        }

        private List<EmptyDirectoryInfo> BuildEmptyDirectories(ScanOptions options)
        {
            List<EmptyDirectoryInfo> result = new List<EmptyDirectoryInfo>();
            int skipped = 0;
            List<string> roots = ScanRoots(options, ref skipped);
            foreach (string root in roots)
            {
                CollectEmptyDirectories(new DirectoryInfo(root), options, result, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            }
            return result
                .Where(d => !d.IsSensitive)
                .OrderByDescending(d => d.ModifiedAt)
                .Take(500)
                .ToList();
        }

        private bool CollectEmptyDirectories(DirectoryInfo directory, ScanOptions options, List<EmptyDirectoryInfo> output, HashSet<string> visited)
        {
            string path;
            try
            {
                path = directory.FullName;
            }
            catch
            {
                return false;
            }
            string normalized = WindowsStorageSafety.Normalize(path);
            if (!visited.Add(normalized) || ShouldSkipDirectory(directory, options, path)) return false;

            FileSystemInfo[] children;
            try
            {
                children = directory.GetFileSystemInfos();
            }
            catch
            {
                return false;
            }
            if (children.Length == 0)
            {
                output.Add(new EmptyDirectoryInfo
                {
                    Path = path,
                    ModifiedAt = directory.LastWriteTime.ToUnixMilliseconds(),
                    IsSensitive = WindowsStorageSafety.IsSensitivePath(path)
                });
                return true;
            }
            bool hasRemainingChild = false;
            foreach (FileSystemInfo child in children)
            {
                DirectoryInfo childDir = child as DirectoryInfo;
                if (childDir != null)
                {
                    bool empty = CollectEmptyDirectories(childDir, options, output, visited);
                    if (!empty) hasRemainingChild = true;
                }
                else
                {
                    hasRemainingChild = true;
                }
            }
            return !hasRemainingChild;
        }

        private List<ResidualDirectoryInfo> BuildResidualDirectories(List<DirectoryStat> directoryStats)
        {
            HashSet<string> installedNames = InstalledApplicationNames();
            List<ResidualDirectoryInfo> result = new List<ResidualDirectoryInfo>();
            foreach (DirectoryStat stat in directoryStats)
            {
                if (stat.IsSensitive) continue;
                string appName = AppNameFromPath(stat.Path);
                if (String.IsNullOrWhiteSpace(appName)) continue;
                if (installedNames.Contains(appName)) continue;
                if (!LooksLikeAppDataPath(stat.Path)) continue;
                if (stat.SizeBytes < 1024L * 1024L) continue;
                result.Add(new ResidualDirectoryInfo
                {
                    Path = stat.Path,
                    PackageName = appName,
                    SizeBytes = stat.SizeBytes,
                    FileCount = stat.FileCount,
                    Files = stat.Files
                });
            }
            return result.OrderByDescending(r => r.SizeBytes).Take(50).ToList();
        }

        private List<HardLinkGroup> BuildHardLinkGroups(List<ScannedFile> files)
        {
            Dictionary<string, List<ScannedFile>> groups = new Dictionary<string, List<ScannedFile>>(StringComparer.OrdinalIgnoreCase);
            foreach (ScannedFile file in files)
            {
                if (file.IsDirectory) continue;
                FileIdentity identity;
                if (!TryGetFileIdentity(file.Path, out identity)) continue;
                if (identity.NumberOfLinks <= 1) continue;
                string key = identity.VolumeSerialNumber.ToString() + ":" + identity.FileIndex.ToString();
                List<ScannedFile> list;
                if (!groups.TryGetValue(key, out list))
                {
                    list = new List<ScannedFile>();
                    groups[key] = list;
                }
                list.Add(file);
            }
            return groups
                .Where(pair => pair.Value.Count > 1)
                .Select(pair => new HardLinkGroup
                {
                    DeviceId = pair.Value.Count > 0 ? TryIdentityDevice(pair.Value[0].Path) : 0UL,
                    Inode = ParseInode(pair.Key),
                    Files = pair.Value.OrderBy(f => f.Path).ToList()
                })
                .OrderByDescending(g => g.FileCount)
                .Take(80)
                .ToList();
        }

        private ulong TryIdentityDevice(string path)
        {
            FileIdentity identity;
            return TryGetFileIdentity(path, out identity) ? identity.VolumeSerialNumber : 0UL;
        }

        private ulong ParseInode(string key)
        {
            int index = key.IndexOf(':');
            ulong value;
            return index >= 0 && UInt64.TryParse(key.Substring(index + 1), out value) ? value : 0UL;
        }

        private List<CleanupSuggestion> BuildCleanupSuggestions(ScanReport report)
        {
            long oneHundredMb = 100L * 1024L * 1024L;
            long twoHundredMb = 200L * 1024L * 1024L;
            long thirtyDaysMs = 30L * 24L * 60L * 60L * 1000L;
            long now = DateTimeOffset.Now.ToUnixTimeMillisecondsCompat();

            List<ScannedFile> recycleFiles = report.RecycleEntries.Select(e => e.ToScannedFile()).ToList();
            List<ScannedFile> largeFiles = new List<ScannedFile>();
            List<ScannedFile> largeVideos = new List<ScannedFile>();
            List<ScannedFile> tempFiles = new List<ScannedFile>();
            List<ScannedFile> emptyFiles = new List<ScannedFile>();
            List<ScannedFile> screenshots = new List<ScannedFile>();
            List<ScannedFile> installers = new List<ScannedFile>();
            List<ScannedFile> archives = new List<ScannedFile>();
            List<ScannedFile> downloads = new List<ScannedFile>();
            List<ScannedFile> oldDownloads = new List<ScannedFile>();

            foreach (ScannedFile file in report.Files)
            {
                string normalized = WindowsStorageSafety.Normalize(file.Path);
                if (file.SizeBytes >= oneHundredMb) largeFiles.Add(file);
                if (file.Category == FileCategory.Video && file.SizeBytes >= twoHundredMb) largeVideos.Add(file);
                if (_tempExtensions.Contains(file.Extension) ||
                    normalized.Contains("/cache/") ||
                    normalized.Contains("/temp/") ||
                    normalized.Contains("/tmp/"))
                {
                    tempFiles.Add(file);
                }
                if (file.SizeBytes == 0L) emptyFiles.Add(file);
                if (file.Category == FileCategory.Screenshot ||
                    normalized.Contains("/screenrecorder/") ||
                    file.Name.IndexOf("screenrecord", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    screenshots.Add(file);
                }
                if (file.Category == FileCategory.Apk || file.Category == FileCategory.Executable) installers.Add(file);
                if (file.Category == FileCategory.Archive) archives.Add(file);
                if (normalized.Contains("/downloads/") || normalized.Contains("/download/"))
                {
                    downloads.Add(file);
                    if (now - file.ModifiedAt > thirtyDaysMs) oldDownloads.Add(file);
                }
            }

            List<ScannedFile> exactDuplicates = DistinctFiles(report.DuplicateGroups.SelectMany(g => g.RemovableFiles));
            List<ScannedFile> exactDuplicateReviewFiles = DistinctFiles(report.DuplicateGroups.SelectMany(g => g.Files));
            List<ScannedFile> similarImages = DistinctFiles(report.ImageSimilarityGroups.SelectMany(g => g.LowerQualityFiles));
            List<ScannedFile> similarImageReviewFiles = DistinctFiles(report.ImageSimilarityGroups.SelectMany(g => g.Files));
            List<ScannedFile> directoryUsageFiles = DistinctFiles(report.DirectoryStats.Where(d => !d.IsSensitive).Take(8).SelectMany(d => d.Files));
            List<ScannedFile> appCleanupFiles = DistinctFiles(report.AppCleanupGroups.Where(g => !g.IsSensitive).SelectMany(g => g.Files));
            List<ScannedFile> appCleanupReviewFiles = DistinctFiles(report.AppCleanupGroups.SelectMany(g => g.Files));
            List<ScannedFile> ruleFiles = DistinctFiles(report.RuleMatchGroups.Where(g => g.RiskLevel <= 1).SelectMany(g => g.Files));
            List<ScannedFile> ruleReviewFiles = DistinctFiles(report.RuleMatchGroups.SelectMany(g => g.Files));
            List<ScannedFile> emptyDirectoryFiles = report.EmptyDirectories.Select(ToScannedFile).ToList();
            List<ScannedFile> residualFiles = DistinctFiles(report.ResidualDirectories.SelectMany(r => r.Files));
            List<ScannedFile> hardLinkFiles = DistinctFiles(report.HardLinkGroups.SelectMany(g => g.Files));

            List<CleanupSuggestion> suggestions = new List<CleanupSuggestion>();
            AddSuggestion(suggestions, recycleFiles, CleanupType.RecycleBin, "回收站", "最近移入应用回收站的项目，可恢复，也可彻底删除。", recycleFiles);
            AddSuggestion(suggestions, appCleanupReviewFiles, CleanupType.AppCache, "应用缓存", "常见应用缓存、缩略图、日志和临时文件。默认只处理非敏感目录。", appCleanupFiles);
            AddSuggestion(suggestions, ruleReviewFiles, CleanupType.CleanupRules, "规则库命中", "内置规则识别日志、临时文件、缩略图、旧备份和网络缓存。", ruleFiles);
            AddSuggestion(suggestions, residualFiles, CleanupType.UninstalledAppResidue, "卸载残留", "AppData 中疑似已卸载应用留下的目录和文件，建议先人工确认。", residualFiles);
            AddSuggestion(suggestions, emptyDirectoryFiles, CleanupType.EmptyDirectories, "空文件夹", "没有文件内容的空目录，会先移入应用回收站，必要时可恢复。", emptyDirectoryFiles);
            AddSuggestion(suggestions, hardLinkFiles, CleanupType.HardLinks, "硬链接", "识别指向同一文件记录的多个路径，仅用于核对，默认不参与批量删除。", new List<ScannedFile>());
            AddSuggestion(suggestions, largeFiles, CleanupType.LargeFiles, "大文件", "超过 100MB 的文件，适合先人工确认。", SafeActionFiles(largeFiles));
            AddSuggestion(suggestions, largeVideos, CleanupType.LargeVideos, "超大视频", "超过 200MB 的视频文件，通常是空间占用重点。", SafeActionFiles(largeVideos));
            AddSuggestion(suggestions, exactDuplicateReviewFiles, CleanupType.Duplicates, "重复文件", "内容哈希完全一致。列表显示整组文件，一键处理只移动推荐副本。", SafeActionFiles(exactDuplicates));
            AddSuggestion(suggestions, similarImageReviewFiles, CleanupType.SimilarImages, "相似图片", "画面相近的图片。列表显示整组图片，一键处理只移动低质量副本。", SafeActionFiles(similarImages));
            AddSuggestion(suggestions, report.LowResolutionImages, CleanupType.LowResolutionImages, "低分辨率图片", "低于 100 万像素或相似组中的低质量图片，建议人工确认。", SafeActionFiles(report.LowResolutionImages));
            AddSuggestion(suggestions, tempFiles, CleanupType.TempFiles, "临时/日志文件", "常见缓存残留、下载中断文件和日志文件。", SafeActionFiles(tempFiles));
            AddSuggestion(suggestions, emptyFiles, CleanupType.EmptyFiles, "空文件", "大小为 0B 的文件，通常可以清理，但仍会先移入回收站。", SafeActionFiles(emptyFiles));
            AddSuggestion(suggestions, screenshots, CleanupType.Screenshots, "截图和录屏", "截图、录屏常被遗忘，建议定期检查。", SafeActionFiles(screenshots));
            AddSuggestion(suggestions, installers, CleanupType.Installers, "安装包", "Windows 安装包、可执行安装器和 APK/XAPK 安装包。", SafeActionFiles(installers));
            AddSuggestion(suggestions, new List<ScannedFile>(), CleanupType.InstalledApks, "已安装过的 APK", "Windows 无系统级 APK 安装状态，保留分类入口。", new List<ScannedFile>());
            AddSuggestion(suggestions, new List<ScannedFile>(), CleanupType.OldApks, "旧版本 APK", "Windows 无 Android 包管理器，保留分类入口。", new List<ScannedFile>());
            AddSuggestion(suggestions, DuplicateApks(report.ApkFiles), CleanupType.DuplicateApks, "重复 APK", "按文件名推断的重复 APK，默认保留最新文件。", SafeActionFiles(DuplicateApks(report.ApkFiles)));
            AddSuggestion(suggestions, archives, CleanupType.Archives, "压缩包", "ZIP、RAR、7Z 等归档文件，常占用较多空间。", SafeActionFiles(archives));
            AddSuggestion(suggestions, downloads, CleanupType.Downloads, "下载文件", "下载目录中的文件，建议按时间和大小筛选。", SafeActionFiles(downloads));
            AddSuggestion(suggestions, oldDownloads, CleanupType.OldDownloads, "旧下载文件", "下载目录中 30 天以上没有修改的文件。", SafeActionFiles(oldDownloads));
            AddSuggestion(suggestions, directoryUsageFiles, CleanupType.DirectoryUsage, "目录占用", DirectoryUsageDescription(report.DirectoryStats), SafeActionFiles(directoryUsageFiles));

            return suggestions
                .Where(s => s.Files.Count > 0)
                .OrderByDescending(s => s.Type == CleanupType.RecycleBin ? 1 : 0)
                .ThenByDescending(s => s.SizeBytes)
                .ToList();
        }

        private void AddSuggestion(List<CleanupSuggestion> suggestions, List<ScannedFile> files, CleanupType type, string title, string description, List<ScannedFile> actionFiles)
        {
            if (files == null || files.Count == 0) return;
            suggestions.Add(new CleanupSuggestion
            {
                Type = type,
                Title = title,
                Description = description,
                Files = files.OrderByDescending(f => f.SizeBytes).ToList(),
                ActionFiles = actionFiles == null ? files.OrderByDescending(f => f.SizeBytes).ToList() : actionFiles.OrderByDescending(f => f.SizeBytes).ToList()
            });
        }

        private List<ScannedFile> SafeActionFiles(IEnumerable<ScannedFile> files)
        {
            return DistinctFiles(files.Where(f => !WindowsStorageSafety.IsSensitivePath(f.Path)));
        }

        private List<ScannedFile> DistinctFiles(IEnumerable<ScannedFile> files)
        {
            return files
                .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        }

        private string DirectoryUsageDescription(List<DirectoryStat> directoryStats)
        {
            List<string> parts = directoryStats.Take(3).Select(d =>
            {
                string name = "";
                try { name = new DirectoryInfo(d.Path).Name; } catch { name = d.Path; }
                if (String.IsNullOrWhiteSpace(name)) name = d.Path;
                return name + " " + d.SizeBytes.FormatBytes();
            }).ToList();
            if (parts.Count == 0) return "按文件夹统计空间占用，帮助定位空间被谁占用了。";
            return "空间占用靠前：" + String.Join("，", parts.ToArray());
        }

        private List<ScannedFile> DuplicateApks(List<ApkFileInfo> apkFiles)
        {
            List<ScannedFile> result = new List<ScannedFile>();
            foreach (IGrouping<string, ApkFileInfo> group in apkFiles.GroupBy(a => NormalizeApkIdentity(a), StringComparer.OrdinalIgnoreCase))
            {
                List<ApkFileInfo> list = group.OrderByDescending(a => a.File.ModifiedAt).ToList();
                if (list.Count > 1) result.AddRange(list.Skip(1).Select(a => a.File));
            }
            return result;
        }

        private string NormalizeApkIdentity(ApkFileInfo apk)
        {
            string packageName = apk.PackageName;
            if (String.IsNullOrWhiteSpace(packageName)) packageName = Path.GetFileNameWithoutExtension(apk.File.Name);
            string version = apk.VersionName ?? "";
            return packageName + ":" + version;
        }

        private ScannedFile ChooseKeepFile(List<ScannedFile> files)
        {
            return files
                .OrderBy(f => WindowsStorageSafety.IsSensitivePath(f.Path) ? 0 : 1)
                .ThenBy(f => f.ModifiedAt)
                .ThenBy(f => f.SizeBytes)
                .Last();
        }

        private string CacheKey(ScannedFile file)
        {
            return file.Path + "|" + file.SizeBytes.ToString() + "|" + file.ModifiedAt.ToString();
        }

        private string PartialHashFile(ScannedFile file)
        {
            string key = CacheKey(file);
            string cached;
            if (_partialHashCache.TryGetValue(key, out cached)) return cached;
            try
            {
                using (SHA256 sha = SHA256.Create())
                {
                    using (FileStream stream = File.Open(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        UpdateDigest(stream, sha, (int)Math.Min(file.SizeBytes, FingerprintBytes));
                    }
                    if (file.SizeBytes > FingerprintBytes)
                    {
                        using (FileStream stream = File.Open(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            SkipFully(stream, Math.Max(0L, file.SizeBytes - FingerprintBytes));
                            UpdateDigest(stream, sha, FingerprintBytes);
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    string hash = BytesToHex(sha.Hash);
                    _partialHashCache[key] = hash;
                    return hash;
                }
            }
            catch
            {
                return null;
            }
        }

        private string HashFile(ScannedFile file)
        {
            string key = CacheKey(file);
            string cached;
            if (_fullHashCache.TryGetValue(key, out cached)) return cached;
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream stream = File.Open(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] buffer = new byte[1024 * 1024];
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        sha.TransformBlock(buffer, 0, read, null, 0);
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    string hash = BytesToHex(sha.Hash);
                    _fullHashCache[key] = hash;
                    return hash;
                }
            }
            catch
            {
                return null;
            }
        }

        private void UpdateDigest(FileStream stream, HashAlgorithm hash, int byteLimit)
        {
            byte[] buffer = new byte[81920];
            int remaining = byteLimit;
            while (remaining > 0)
            {
                int read = stream.Read(buffer, 0, Math.Min(buffer.Length, remaining));
                if (read <= 0) break;
                hash.TransformBlock(buffer, 0, read, null, 0);
                remaining -= read;
            }
        }

        private void SkipFully(FileStream stream, long bytes)
        {
            if (bytes <= 0L) return;
            stream.Seek(bytes, SeekOrigin.Begin);
        }

        private string BytesToHex(byte[] bytes)
        {
            StringBuilder builder = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) builder.Append(bytes[i].ToString("x2"));
            return builder.ToString();
        }

        private ImageQualityInfo ReadImageQuality(ScannedFile file)
        {
            string key = CacheKey(file);
            ImageQualityInfo cached;
            if (_imageQualityCache.TryGetValue(key, out cached)) return cached;
            try
            {
                using (FileStream stream = File.Open(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (Image image = Image.FromStream(stream, false, false))
                {
                    ImageQualityInfo info = new ImageQualityInfo
                    {
                        File = file,
                        Width = image.Width,
                        Height = image.Height,
                        PerceptualHash = AverageHash(image)
                    };
                    _imageQualityCache[key] = info;
                    return info;
                }
            }
            catch
            {
                _imageQualityCache[key] = null;
                return null;
            }
        }

        private ulong? AverageHash(Image source)
        {
            try
            {
                using (Bitmap small = new Bitmap(8, 8))
                using (Graphics graphics = Graphics.FromImage(small))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, 0, 0, 8, 8);
                    int[] luminance = new int[64];
                    int sum = 0;
                    int index = 0;
                    for (int y = 0; y < 8; y++)
                    {
                        for (int x = 0; x < 8; x++)
                        {
                            Color color = small.GetPixel(x, y);
                            int value = (color.R * 30 + color.G * 59 + color.B * 11) / 100;
                            luminance[index++] = value;
                            sum += value;
                        }
                    }
                    int average = sum / 64;
                    ulong hash = 0UL;
                    for (int bit = 0; bit < luminance.Length; bit++)
                    {
                        if (luminance[bit] >= average) hash |= 1UL << bit;
                    }
                    return hash;
                }
            }
            catch
            {
                return null;
            }
        }

        private int HammingDistance(ulong left, ulong right)
        {
            ulong value = left ^ right;
            int count = 0;
            while (value != 0UL)
            {
                value &= value - 1UL;
                count++;
            }
            return count;
        }

        private bool IsAppCleanupCandidate(ScannedFile file)
        {
            string path = WindowsStorageSafety.Normalize(file.Path);
            string name = (file.Name ?? "").ToLowerInvariant();
            if (path.Contains("/database/") || name.EndsWith(".db") || name.EndsWith(".sqlite")) return false;
            return path.Contains("/cache/") ||
                path.Contains("/temp/") ||
                path.Contains("/tmp/") ||
                path.Contains("/thumb") ||
                path.Contains("/log/") ||
                path.Contains("/logs/") ||
                _tempExtensions.Contains(file.Extension) ||
                name.EndsWith(".log");
        }

        private bool LooksLikeAppDataPath(string path)
        {
            string normalized = WindowsStorageSafety.Normalize(path);
            return normalized.Contains("/appdata/local/") || normalized.Contains("/appdata/roaming/");
        }

        private string AppNameFromPath(string path)
        {
            string normalized = path.Replace('\\', '/');
            string[] markers = { "/AppData/Local/", "/AppData/Roaming/", "/AppData/LocalLow/" };
            for (int i = 0; i < markers.Length; i++)
            {
                int index = normalized.IndexOf(markers[i], StringComparison.OrdinalIgnoreCase);
                if (index >= 0)
                {
                    string rest = normalized.Substring(index + markers[i].Length);
                    string first = rest.Split('/').FirstOrDefault();
                    if (!String.IsNullOrWhiteSpace(first)) return first;
                }
            }
            string parent = "";
            try { parent = Path.GetFileName(Path.GetDirectoryName(path)); } catch { parent = ""; }
            return parent;
        }

        private HashSet<string> InstalledApplicationNames()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ReadInstalledNames(names, Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            ReadInstalledNames(names, Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            ReadInstalledNames(names, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall");
            return names;
        }

        private void ReadInstalledNames(HashSet<string> names, RegistryKey hive, string path)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(path))
                {
                    if (key == null) return;
                    foreach (string subName in key.GetSubKeyNames())
                    {
                        using (RegistryKey sub = key.OpenSubKey(subName))
                        {
                            if (sub == null) continue;
                            object value = sub.GetValue("DisplayName");
                            string displayName = value == null ? null : value.ToString();
                            if (!String.IsNullOrWhiteSpace(displayName))
                            {
                                names.Add(displayName);
                                names.Add(displayName.Split(' ')[0]);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public List<RecycleEntry> RecycleEntries()
        {
            List<RecycleEntry> result = new List<RecycleEntry>();
            if (!File.Exists(RecycleIndexFile)) return result;
            try
            {
                foreach (string line in File.ReadAllLines(RecycleIndexFile, Encoding.UTF8))
                {
                    RecycleEntry entry = DecodeRecycleEntry(line);
                    if (entry != null && (File.Exists(entry.TrashPath) || Directory.Exists(entry.TrashPath)))
                    {
                        result.Add(entry);
                    }
                }
            }
            catch
            {
            }
            return result.OrderByDescending(e => e.DeletedAt).ToList();
        }

        public DeleteResult DeleteFiles(List<ScannedFile> files)
        {
            DeleteResult result = new DeleteResult();
            List<RecycleEntry> entries = RecycleEntries();
            Directory.CreateDirectory(RecycleDirectory);

            foreach (ScannedFile file in files)
            {
                if (file == null || String.IsNullOrWhiteSpace(file.Path) || WindowsStorageSafety.IsSensitivePath(file.Path))
                {
                    result.FailedFiles.Add(file);
                    continue;
                }
                string source = file.Path;
                string id = DateTimeOffset.Now.ToUnixTimeMillisecondsCompat().ToString() + "_" + Guid.NewGuid().ToString("N");
                string target = UniqueDestination(RecycleDirectory, id + "_" + file.Name);
                bool ok = MovePath(source, target, file.IsDirectory);
                if (ok)
                {
                    result.DeletedFiles.Add(file);
                    entries.Add(new RecycleEntry
                    {
                        Id = id,
                        OriginalPath = source,
                        TrashPath = target,
                        Name = file.Name,
                        Extension = file.Extension,
                        SizeBytes = file.SizeBytes,
                        DeletedAt = DateTimeOffset.Now.ToUnixTimeMillisecondsCompat(),
                        Category = file.Category,
                        IsDirectory = file.IsDirectory
                    });
                }
                else
                {
                    result.FailedFiles.Add(file);
                }
            }

            WriteRecycleEntries(entries);
            return result;
        }

        public DeleteResult DeleteFilesToSystemRecycle(List<ScannedFile> files)
        {
            DeleteResult result = new DeleteResult();
            List<ScannedFile> candidates = new List<ScannedFile>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ScannedFile file in files ?? new List<ScannedFile>())
            {
                if (file == null || String.IsNullOrWhiteSpace(file.Path) || WindowsStorageSafety.IsSensitivePath(file.Path))
                {
                    result.FailedFiles.Add(file);
                    continue;
                }
                if (!PathExists(file.Path))
                {
                    result.FailedFiles.Add(file);
                    continue;
                }
                if (seen.Add(file.Path)) candidates.Add(file);
            }

            if (candidates.Count == 0) return result;

            bool shellOk = TryShellRecycle(candidates);
            if (shellOk)
            {
                foreach (ScannedFile file in candidates)
                {
                    if (!PathExists(file.Path)) result.DeletedFiles.Add(file);
                    else result.FailedFiles.Add(file);
                }
                return result;
            }

            foreach (ScannedFile file in candidates)
            {
                if (TryRecycleSingle(file))
                {
                    result.DeletedFiles.Add(file);
                }
                else
                {
                    result.FailedFiles.Add(file);
                }
            }
            return result;
        }

        private bool TryRecycleSingle(ScannedFile file)
        {
            try
            {
                if (file.IsDirectory || Directory.Exists(file.Path))
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(
                        file.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                else if (File.Exists(file.Path))
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                        file.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                else
                {
                    return false;
                }
                return !PathExists(file.Path);
            }
            catch
            {
                return false;
            }
        }

        private bool TryShellRecycle(List<ScannedFile> files)
        {
            try
            {
                string from = String.Join("\0", files.Select(f => f.Path).ToArray()) + "\0\0";
                SHFILEOPSTRUCT operation = new SHFILEOPSTRUCT
                {
                    hwnd = IntPtr.Zero,
                    wFunc = FO_DELETE,
                    pFrom = from,
                    pTo = null,
                    fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT
                };
                int code = SHFileOperation(ref operation);
                return code == 0 && !operation.fAnyOperationsAborted;
            }
            catch
            {
                return false;
            }
        }

        private bool PathExists(string path)
        {
            return File.Exists(path) || Directory.Exists(path);
        }

        private const uint FO_DELETE = 0x0003;
        private const ushort FOF_SILENT = 0x0004;
        private const ushort FOF_NOCONFIRMATION = 0x0010;
        private const ushort FOF_ALLOWUNDO = 0x0040;
        private const ushort FOF_NOERRORUI = 0x0400;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

        public RecycleOperationResult RestoreRecycleEntries(List<RecycleEntry> entries)
        {
            RecycleOperationResult result = new RecycleOperationResult();
            List<RecycleEntry> current = RecycleEntries();
            foreach (RecycleEntry entry in entries)
            {
                string target = UniqueDestination(Path.GetDirectoryName(entry.OriginalPath), Path.GetFileName(entry.OriginalPath));
                bool ok = MovePath(entry.TrashPath, target, entry.IsDirectory);
                if (ok)
                {
                    result.CompletedEntries.Add(entry);
                    current.RemoveAll(e => e.Id == entry.Id);
                }
                else
                {
                    result.FailedEntries.Add(entry);
                }
            }
            WriteRecycleEntries(current);
            return result;
        }

        public RecycleOperationResult PermanentlyDeleteRecycleEntries(List<RecycleEntry> entries)
        {
            RecycleOperationResult result = new RecycleOperationResult();
            List<RecycleEntry> current = RecycleEntries();
            string recycle = Path.GetFullPath(RecycleDirectory);
            foreach (RecycleEntry entry in entries)
            {
                bool ok = false;
                try
                {
                    string trash = Path.GetFullPath(entry.TrashPath);
                    if (!WindowsStorageSafety.IsUnderDirectory(trash, recycle))
                    {
                        ok = false;
                    }
                    else if (Directory.Exists(trash))
                    {
                        Directory.Delete(trash, true);
                        ok = true;
                    }
                    else if (File.Exists(trash))
                    {
                        File.Delete(trash);
                        ok = true;
                    }
                    else
                    {
                        ok = true;
                    }
                }
                catch
                {
                    ok = false;
                }

                if (ok)
                {
                    result.CompletedEntries.Add(entry);
                    current.RemoveAll(e => e.Id == entry.Id);
                }
                else
                {
                    result.FailedEntries.Add(entry);
                }
            }
            WriteRecycleEntries(current);
            return result;
        }

        public FileOperationResult RenameFiles(List<ScannedFile> files, string prefix)
        {
            FileOperationResult result = new FileOperationResult();
            if (String.IsNullOrWhiteSpace(prefix)) return result;
            int index = 1;
            foreach (ScannedFile file in files)
            {
                if (file == null || file.IsDirectory || WindowsStorageSafety.IsSensitivePath(file.Path))
                {
                    result.FailedFiles.Add(file);
                    continue;
                }
                try
                {
                    string parent = Path.GetDirectoryName(file.Path);
                    string extension = String.IsNullOrWhiteSpace(file.Extension) ? "" : "." + file.Extension;
                    string nextName = prefix + "_" + index.ToString("000") + extension;
                    string target = UniqueDestination(parent, nextName);
                    File.Move(file.Path, target);
                    result.CompletedFiles.Add(new FileInfo(target).Exists ? ToScannedFile(new FileInfo(target)) : file);
                }
                catch
                {
                    result.FailedFiles.Add(file);
                }
                index++;
            }
            return result;
        }

        public FileOperationResult CopyFilesTo(List<ScannedFile> files, string targetDirectory)
        {
            return CopyOrMove(files, targetDirectory, false);
        }

        public FileOperationResult MoveFilesTo(List<ScannedFile> files, string targetDirectory)
        {
            return CopyOrMove(files, targetDirectory, true);
        }

        private FileOperationResult CopyOrMove(List<ScannedFile> files, string targetDirectory, bool move)
        {
            FileOperationResult result = new FileOperationResult();
            if (String.IsNullOrWhiteSpace(targetDirectory) || !Directory.Exists(targetDirectory))
            {
                result.FailedFiles.AddRange(files);
                return result;
            }
            foreach (ScannedFile file in files)
            {
                try
                {
                    string destination = UniqueDestination(targetDirectory, file.Name);
                    if (file.IsDirectory)
                    {
                        if (move) Directory.Move(file.Path, destination);
                        else CopyDirectory(file.Path, destination);
                    }
                    else
                    {
                        if (move) File.Move(file.Path, destination);
                        else File.Copy(file.Path, destination, false);
                    }
                    FileInfo info = new FileInfo(destination);
                    result.CompletedFiles.Add(info.Exists ? ToScannedFile(info) : file);
                }
                catch
                {
                    result.FailedFiles.Add(file);
                }
            }
            return result;
        }

        private void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(directory.Replace(source, destination));
            }
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                File.Copy(file, file.Replace(source, destination), false);
            }
        }

        private bool MovePath(string source, string target, bool isDirectory)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (isDirectory || Directory.Exists(source))
                {
                    Directory.Move(source, target);
                    return true;
                }
                if (File.Exists(source))
                {
                    File.Move(source, target);
                    return true;
                }
            }
            catch
            {
                try
                {
                    if (!isDirectory && File.Exists(source))
                    {
                        File.Copy(source, target, false);
                        File.Delete(source);
                        return true;
                    }
                }
                catch
                {
                }
            }
            return false;
        }

        private string UniqueDestination(string directory, string fileName)
        {
            if (String.IsNullOrWhiteSpace(directory)) directory = AppDataDirectory;
            Directory.CreateDirectory(directory);
            string baseName = Path.GetFileNameWithoutExtension(fileName);
            string extension = Path.GetExtension(fileName);
            string candidate = Path.Combine(directory, fileName);
            int index = 1;
            while (File.Exists(candidate) || Directory.Exists(candidate))
            {
                candidate = Path.Combine(directory, baseName + " (" + index.ToString() + ")" + extension);
                index++;
            }
            return candidate;
        }

        private void WriteRecycleEntries(List<RecycleEntry> entries)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RecycleIndexFile));
            File.WriteAllLines(RecycleIndexFile, entries.Select(EncodeRecycleEntry).ToArray(), Encoding.UTF8);
        }

        private string EncodeRecycleEntry(RecycleEntry entry)
        {
            return String.Join("\t", new[]
            {
                entry.Id,
                Formatters.Base64Encode(entry.OriginalPath),
                Formatters.Base64Encode(entry.TrashPath),
                Formatters.Base64Encode(entry.Name),
                entry.Extension ?? "",
                entry.SizeBytes.ToString(),
                entry.DeletedAt.ToString(),
                entry.Category.ToString(),
                entry.IsDirectory ? "1" : "0"
            });
        }

        private RecycleEntry DecodeRecycleEntry(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) return null;
            string[] parts = line.Split('\t');
            if (parts.Length < 8) return null;
            try
            {
                return new RecycleEntry
                {
                    Id = parts[0],
                    OriginalPath = Formatters.Base64Decode(parts[1]),
                    TrashPath = Formatters.Base64Decode(parts[2]),
                    Name = Formatters.Base64Decode(parts[3]),
                    Extension = parts[4],
                    SizeBytes = Int64.Parse(parts[5]),
                    DeletedAt = Int64.Parse(parts[6]),
                    Category = (FileCategory)Enum.Parse(typeof(FileCategory), parts[7]),
                    IsDirectory = parts.Length > 8 && parts[8] == "1"
                };
            }
            catch
            {
                return null;
            }
        }

        public void SaveScanCache(ScanReport report)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScanCacheFile));
                List<string> lines = new List<string>();
                lines.Add("v1\t" + report.ScannedAt.ToString());
                foreach (ScannedFile file in report.Files)
                {
                    lines.Add(String.Join("\t", new[]
                    {
                        Formatters.Base64Encode(file.Name),
                        Formatters.Base64Encode(file.Path),
                        file.Extension ?? "",
                        file.SizeBytes.ToString(),
                        file.ModifiedAt.ToString(),
                        file.Category.ToString(),
                        file.IsDirectory ? "1" : "0"
                    }));
                }
                File.WriteAllLines(ScanCacheFile, lines.ToArray(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        public ScanReport LoadCachedReport(ScanOptions options)
        {
            if (!File.Exists(ScanCacheFile)) return null;
            try
            {
                string[] lines = File.ReadAllLines(ScanCacheFile, Encoding.UTF8);
                if (lines.Length == 0 || !lines[0].StartsWith("v1\t")) return null;
                List<ScannedFile> files = new List<ScannedFile>();
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] parts = lines[i].Split('\t');
                    if (parts.Length < 7) continue;
                    files.Add(new ScannedFile
                    {
                        Name = Formatters.Base64Decode(parts[0]),
                        Path = Formatters.Base64Decode(parts[1]),
                        Extension = parts[2],
                        SizeBytes = Int64.Parse(parts[3]),
                        ModifiedAt = Int64.Parse(parts[4]),
                        Category = (FileCategory)Enum.Parse(typeof(FileCategory), parts[5]),
                        IsDirectory = parts[6] == "1"
                    });
                }
                return CreateReport(files, 0, options, null);
            }
            catch
            {
                return null;
            }
        }

        public void OpenFile(ScannedFile file)
        {
            if (file == null) return;
            Process.Start(new ProcessStartInfo(file.Path) { UseShellExecute = true });
        }

        public void RevealFile(ScannedFile file)
        {
            if (file == null) return;
            if (file.IsDirectory)
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + file.Path + "\"") { UseShellExecute = true });
            }
            else
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + file.Path + "\"") { UseShellExecute = true });
            }
        }

        private struct FileIdentity
        {
            public ulong VolumeSerialNumber;
            public ulong FileIndex;
            public uint NumberOfLinks;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BY_HANDLE_FILE_INFORMATION
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(IntPtr hFile, out BY_HANDLE_FILE_INFORMATION lpFileInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private bool TryGetFileIdentity(string path, out FileIdentity identity)
        {
            identity = new FileIdentity();
            const uint GENERIC_READ = 0x80000000;
            const uint FILE_SHARE_READ = 0x00000001;
            const uint FILE_SHARE_WRITE = 0x00000002;
            const uint FILE_SHARE_DELETE = 0x00000004;
            const uint OPEN_EXISTING = 3;
            const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

            IntPtr handle = CreateFile(
                path,
                GENERIC_READ,
                FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                IntPtr.Zero,
                OPEN_EXISTING,
                FILE_FLAG_BACKUP_SEMANTICS,
                IntPtr.Zero);

            if (handle == new IntPtr(-1)) return false;
            try
            {
                BY_HANDLE_FILE_INFORMATION info;
                if (!GetFileInformationByHandle(handle, out info)) return false;
                identity.VolumeSerialNumber = info.VolumeSerialNumber;
                identity.FileIndex = ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow;
                identity.NumberOfLinks = info.NumberOfLinks;
                return true;
            }
            finally
            {
                CloseHandle(handle);
            }
        }
    }
}
