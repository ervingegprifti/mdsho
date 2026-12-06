# Third-Party Notices

MDSHO uses the following third-party packages. Each license is compatible with distributing MDSHO under the GPLv3.

## Shipped with the application

The Microsoft Store / sideload MSIX is self-contained, so it also ships the .NET and WPF runtimes. This list is the one shown under "Third Party Notices" in the About window (`src/MDSHO.App/ThirdPartyNotices.cs`); `ThirdPartyNoticesTests` fails when the two drift apart or when a shipped package is missing.

| Package | Version | License | Included packages / files | License text | Project URL | GPLv3-compatible |
| :--- | :--- | :--- | :--- | :--- | :--- | :---: |
| .NET Runtime | 10.0.14 | MIT | Microsoft.NETCore.App runtime pack (win-x64) | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT | https://github.com/dotnet/runtime | Yes |
| WPF (Windows Desktop Runtime) | 10.0.14 | MIT | Microsoft.WindowsDesktop.App runtime pack (win-x64) | https://github.com/dotnet/wpf/blob/main/LICENSE.TXT | https://github.com/dotnet/wpf | Yes |
| Windows SDK for .NET (C#/WinRT projection) | 10.0.19041.57 | Microsoft Windows SDK License | Microsoft.Windows.SDK.NET.Ref: `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll` (C#/WinRT, MIT: https://github.com/microsoft/CsWinRT) | https://aka.ms/WinSDKLicenseURL | https://aka.ms/WinSDKProjectURL | Redistributable Windows component used only to call the MSIX StartupTask API (see note below) |
| Microsoft.Data.Sqlite | 10.0.14 | MIT | Microsoft.Data.Sqlite, Microsoft.Data.Sqlite.Core | https://github.com/dotnet/efcore/blob/main/LICENSE.txt | https://github.com/dotnet/efcore | Yes |
| SQLitePCLRaw | 2.1.13 | Apache-2.0 | SQLitePCLRaw.bundle_e_sqlite3, .core, .provider.e_sqlite3, .lib.e_sqlite3 | https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.TXT | https://github.com/ericsink/SQLitePCL.raw | Yes (Apache-2.0 is compatible with GPLv3) |
| SQLite | 3.53.3 | Public domain | native `e_sqlite3.dll`, inside SQLitePCLRaw.lib.e_sqlite3 | https://www.sqlite.org/copyright.html | https://www.sqlite.org/ | Yes |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | CommunityToolkit.Mvvm (MVVM base classes, commands and source generators) | https://github.com/CommunityToolkit/dotnet/blob/main/License.md | https://github.com/CommunityToolkit/dotnet | Yes |
| Dapper | 2.1.89 | Apache-2.0 | Dapper | https://github.com/DapperLib/Dapper/blob/main/License.txt | https://github.com/DapperLib/Dapper | Yes (Apache-2.0 is compatible with GPLv3) |
| AvalonEdit | 6.3.1.120 | MIT | AvalonEdit (`ICSharpCode.AvalonEdit.dll`, the text editor of the Note window), copyright (c) AvalonEdit Contributors; the licence text ships in `licenses/AvalonEdit-LICENSE.txt` | https://github.com/icsharpcode/AvalonEdit/blob/master/LICENSE | https://github.com/icsharpcode/AvalonEdit | Yes |
| gong-wpf-dragdrop | 4.0.0 | BSD-3-Clause | gong-wpf-dragdrop | https://github.com/punker76/gong-wpf-dragdrop/blob/develop/LICENSE | https://github.com/punker76/gong-wpf-dragdrop | Yes |
| PixiEditor.ColorPicker | 3.4.2.3 | MIT | PixiEditor.ColorPicker, PixiEditor.ColorPicker.Models 1.0.11 | https://github.com/PixiEditor/ColorPicker/blob/master/LICENSE.md | https://github.com/PixiEditor/ColorPicker | Yes |
| Microsoft.Xaml.Behaviors.Wpf | 1.1.31 | MIT | Microsoft.Xaml.Behaviors.Wpf (dependency of PixiEditor.ColorPicker) | https://github.com/microsoft/XamlBehaviorsWpf/blob/master/LICENSE | https://github.com/microsoft/XamlBehaviorsWpf | Yes |
| Serilog | 4.4.0 | Apache-2.0 | Serilog (writes MDSHO's log files) | https://github.com/serilog/serilog/blob/dev/LICENSE | https://github.com/serilog/serilog | Yes (Apache-2.0 is compatible with GPLv3) |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | Serilog.Sinks.File | https://github.com/serilog/serilog-sinks-file/blob/dev/LICENSE | https://github.com/serilog/serilog-sinks-file | Yes (Apache-2.0 is compatible with GPLv3) |
| Serilog.Extensions.Logging | 10.0.0 | Apache-2.0 | Serilog.Extensions.Logging (sends Microsoft.Extensions.Logging to the log files) | https://github.com/serilog/serilog-extensions-logging/blob/dev/LICENSE | https://github.com/serilog/serilog-extensions-logging | Yes (Apache-2.0 is compatible with GPLv3) |
| Microsoft.Extensions.Hosting | 10.0.13 | MIT | Microsoft.Extensions.Hosting and its dependencies: .Hosting.Abstractions, .DependencyInjection(.Abstractions), .Logging(.Abstractions, .Configuration, .Console, .Debug, .EventLog, .EventSource), .Configuration(.Abstractions, .Binder, .CommandLine, .EnvironmentVariables, .FileExtensions, .Json, .UserSecrets), .Diagnostics(.Abstractions), .FileProviders.Abstractions, .FileProviders.Physical, .FileSystemGlobbing, .Options(.ConfigurationExtensions), .Primitives (the app's service container) | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT | https://github.com/dotnet/runtime | Yes |

Note on the Windows SDK projection: it comes with the `net10.0-windows10.0.19041.0` target framework and is a standard, freely redistributable part of every .NET app that calls Windows Runtime APIs; MDSHO's own source does not include it.

Build-time only (not shipped): `Microsoft.Windows.SDK.BuildTools` is referenced by the MSIX packaging project with `PrivateAssets="all"` and only provides the packaging tools.

## Fonts that come with MDSHO

The note fonts in the "Comes with MDSHO" part of a note's font menu. Each is embedded from
`src/MDSHO.App/Assets/Fonts` (Regular weight only) and shows under "Third Party Notices" in the About window. The
licence texts are in `assets/Font/licenses` and ship with the app in `Assets/Fonts/licenses`. The GUST Font License
is built on the LPPL 1.3c, so `LPPL-1.3c.txt` ships next to it. IBM Plex Mono 2.5.0 is the release; the font file
itself says version 2.005.

| Font | Version | License | Included files | License text | Project URL | GPLv3-compatible |
| :--- | :--- | :--- | :--- | :--- | :--- | :---: |
| JetBrains Mono | 2.304 | OFL-1.1 | `JetBrainsMono-Regular.ttf` | https://github.com/JetBrains/JetBrainsMono/blob/master/OFL.txt | https://github.com/JetBrains/JetBrainsMono | Font data shipped beside the GPL code, not linked into it (see note) |
| Source Code Pro | 2.042 | OFL-1.1 | `SourceCodePro-Regular.ttf` | https://github.com/adobe-fonts/source-code-pro/blob/release/LICENSE.md | https://github.com/adobe-fonts/source-code-pro | Font data shipped beside the GPL code, not linked into it (see note) |
| IBM Plex Mono | 2.5.0 | OFL-1.1 | `IBMPlexMono-Regular.ttf` | https://github.com/IBM/plex/blob/master/LICENSE.txt | https://github.com/IBM/plex | Font data shipped beside the GPL code, not linked into it (see note) |
| Latin Modern Roman | 2.004 | GUST Font License | `lmroman10-regular.otf` | https://www.gust.org.pl/projects/e-foundry/licenses | https://www.gust.org.pl/projects/e-foundry/latin-modern | Font data shipped beside the GPL code, not linked into it (see note) |
| Latin Modern Mono | 2.004 | GUST Font License | `lmmono10-regular.otf` | https://www.gust.org.pl/projects/e-foundry/licenses | https://www.gust.org.pl/projects/e-foundry/latin-modern | Font data shipped beside the GPL code, not linked into it (see note) |

Note on the fonts: the FSF lists the OFL and LPPL-based licences as free but not GPL-compatible for code. The fonts are
separate data files that MDSHO loads at run time, with their own licence texts, which both licences allow.

## AvalonEdit licence

```
MIT License

Copyright (c) AvalonEdit Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Tests only (not shipped)

| Package | Version | License | Project URL |
| :--- | :--- | :--- | :--- |
| xunit | 2.9.3 | Apache-2.0 | https://github.com/xunit/xunit |
| xunit.runner.visualstudio | 3.1.4 | MIT | https://github.com/xunit/visualstudio.xunit |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | https://github.com/microsoft/vstest |

The full license texts are included in each NuGet package and in the shipped build output. Copyright remains with the respective authors.
