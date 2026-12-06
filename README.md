# Favicon 清理器

Windows x64 便携工具，按网页网址关键字或域名清理 Chromium 浏览器缓存的网站图标。`FaviconCleaner.exe` 可直接运行，无需安装或另行安装 .NET。[GitHub Releases](https://github.com/qiuxtao/Favicon-Cleaner/releases)

## 使用

1. 启动工具。可以先退出要清理的浏览器。
2. 输入关键字，勾选要清理的浏览器配置。完整网页网址包含关键字即可匹配，忽略大小写。勾选「精确匹配域名」后，输入主机名或 HTTP(S) 网址，只有网页域名与输入的主机名完全一致才会匹配。
3. 点击「预览详情」可逐条查看匹配记录的浏览器配置、网页网址和图标网址。每页最多显示 250 条，记录较多时可翻页。点击「清理图标」并确认后执行清理。

两种操作都会检查浏览器进程。检测到相关进程时，预览可选择强制结束后继续或取消。清理还可以选择直接尝试。

工具自动查找 Chrome、Edge、Brave、Vivaldi 和 Chromium 的标准配置。使用自定义配置目录或其他兼容的 Chromium 浏览器时，通过「添加配置文件夹」选择含 `Favicons` 文件的目录。

强制结束可能关闭同一浏览器的其他窗口，并丢失未保存的内容。手动添加的非标准配置按实际占用其 `Favicons` 数据库的已识别浏览器进程检测。

预览与清理使用相同的匹配范围。清理会保留其他页面仍在使用的共享图标。浏览器会在下次访问网站时重新获取图标。

## 从源码打包

在 Windows 上使用 .NET 8 SDK 构建，产物为 `dist\FaviconCleaner.exe`。

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -o dist
```
