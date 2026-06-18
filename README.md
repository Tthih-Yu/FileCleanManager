# 文件清理管家

文件清理管家是一个本地存储整理工具项目，包含 Android 应用和独立的 Windows 桌面版 CleanWin。它通过扫描设备文件、统计空间占用、按文件类型和清理规则分类，帮助用户更直观地发现大文件、缓存、安装包、下载文件和其他可能不再需要的内容。

项目强调本地处理和用户确认：扫描、分析和清理操作都在本机完成，删除前会展示文件列表和风险提示。

## 功能特性

- 文件扫描：扫描外部存储或指定目录，整理文件大小、类型、路径和修改时间。
- 分类统计：按图片、视频、音频、文档、压缩包、安装包等类型汇总空间占用。
- 清理建议：识别大文件、旧下载、截图录屏、安装包、临时文件、日志和缩略图缓存。
- 高级分析：支持重复文件、相似图片、低分辨率图片、空文件夹和硬链接等可选检查。
- 安全提示：对相册、聊天应用、Android 数据目录等高风险路径给出提示，避免误删重要数据。
- 回收站机制：Android 端清理文件会先移入应用内回收站，可恢复或彻底删除。
- Windows 版：CleanWin 提供目录扫描、空间统计、文件分类和 Windows 回收站删除能力。

## 项目结构

```text
.
├── app/                 # Android 应用源码
├── CleanWin/            # Windows 桌面版源码
├── gradle/              # Gradle Wrapper 与版本目录
├── build.gradle.kts     # 根项目 Gradle 配置
├── settings.gradle.kts  # Gradle 模块配置
└── README.md            # 项目说明
```

## Android 应用

Android 应用位于 `app/`，当前应用名为“文件清理管家”，包名为 `com.example.clean`。

### 环境要求

- Android Studio 或 Android SDK
- JDK 17+
- Android SDK Platform 36

### 构建调试包

Windows：

```powershell
.\gradlew.bat assembleDebug
```

macOS / Linux：

```bash
./gradlew assembleDebug
```

构建完成后，调试包通常位于：

```text
app/build/outputs/apk/debug/
```

### 权限说明

为了扫描和整理本地文件，Android 端会请求存储读取权限；在 Android 11 及以上系统中，会引导用户授予“管理所有文件”权限。该权限仅用于本地文件扫描、分类和清理，发布到应用商店前请根据平台要求补充隐私政策和权限用途说明。

## CleanWin

CleanWin 是 Windows 桌面版实现，源码位于 `CleanWin/`。它使用普通用户权限扫描目录，建立内存索引，并提供空间占用统计和文件分类浏览。

构建：

```powershell
cd CleanWin
.\build.ps1
```

输出文件：

```text
CleanWin/dist/CleanWin.exe
```

更多说明见 `CleanWin/README.md`。



## 贡献

欢迎提交 issue 或 pull request。比较适合贡献的方向包括：

- 优化 Android 扫描性能和大目录体验。
- 补充更多安全的清理规则。
- 改进文件预览、筛选和批量操作体验。
- 为 CleanWin 增加更完整的目录统计和搜索能力。
- 补充测试、截图、使用文档和多语言文案。

