# Projects and dependencies analysis

This document provides a comprehensive overview of the projects and their dependencies in the context of upgrading to .NETCoreApp,Version=v10.0.

## Table of Contents

- [Executive Summary](#executive-Summary)
  - [Highlevel Metrics](#highlevel-metrics)
  - [Projects Compatibility](#projects-compatibility)
  - [Package Compatibility](#package-compatibility)
  - [API Compatibility](#api-compatibility)
- [Aggregate NuGet packages details](#aggregate-nuget-packages-details)
- [Top API Migration Challenges](#top-api-migration-challenges)
  - [Technologies and Features](#technologies-and-features)
  - [Most Frequent API Issues](#most-frequent-api-issues)
- [Projects Relationship Graph](#projects-relationship-graph)
- [Project Details](#project-details)

  - [mvvmTemplate.csproj](#mvvmtemplatecsproj)


## Executive Summary

### Highlevel Metrics

| Metric | Count | Status |
| :--- | :---: | :--- |
| Total Projects | 1 | All require upgrade |
| Total NuGet Packages | 2 | 1 need upgrade |
| Total Code Files | 5 |  |
| Total Code Files with Incidents | 5 |  |
| Total Lines of Code | 148 |  |
| Total Number of Issues | 25 |  |
| Estimated LOC to modify | 23+ | at least 15.5% of codebase |

### Projects Compatibility

| Project | Target Framework | Difficulty | Package Issues | API Issues | Est. LOC Impact | Description |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| [mvvmTemplate.csproj](#mvvmtemplatecsproj) | net6.0-windows | 🟢 Low | 1 | 23 | 23+ | Wpf, Sdk Style = True |

### Package Compatibility

| Status | Count | Percentage |
| :--- | :---: | :---: |
| ✅ Compatible | 1 | 50.0% |
| ⚠️ Incompatible | 0 | 0.0% |
| 🔄 Upgrade Recommended | 1 | 50.0% |
| ***Total NuGet Packages*** | ***2*** | ***100%*** |

### API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 21 | High - Require code changes |
| 🟡 Source Incompatible | 0 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 2 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 64 |  |
| ***Total APIs Analyzed*** | ***87*** |  |

## Aggregate NuGet packages details

| Package | Current Version | Suggested Version | Projects | Description |
| :--- | :---: | :---: | :--- | :--- |
| CommunityToolkit.Mvvm | 8.2.2 |  | [mvvmTemplate.csproj](#mvvmtemplatecsproj) | ✅Compatible |
| Microsoft.Extensions.Hosting | 7.0.0 | 10.0.5 | [mvvmTemplate.csproj](#mvvmtemplatecsproj) | NuGet パッケージのアップグレードをおすすめします |

## Top API Migration Challenges

### Technologies and Features

| Technology | Issues | Percentage | Migration Path |
| :--- | :---: | :---: | :--- |
| WPF (Windows Presentation Foundation) | 6 | 26.1% | WPF APIs for building Windows desktop applications with XAML-based UI that are available in .NET on Windows. WPF provides rich desktop UI capabilities with data binding and styling. Enable Windows Desktop support: Option 1 (Recommended): Target net9.0-windows; Option 2: Add <UseWindowsDesktop>true</UseWindowsDesktop>. |

### Most Frequent API Issues

| API | Count | Percentage | Category |
| :--- | :---: | :---: | :--- |
| T:System.Windows.Application | 2 | 8.7% | Binary Incompatible |
| M:System.Windows.Controls.UserControl.#ctor | 2 | 8.7% | Binary Incompatible |
| M:System.Windows.Window.Show | 2 | 8.7% | Binary Incompatible |
| P:System.Windows.Controls.ContentControl.Content | 2 | 8.7% | Binary Incompatible |
| T:System.Windows.Window | 2 | 8.7% | Binary Incompatible |
| M:System.Windows.Window.#ctor | 2 | 8.7% | Binary Incompatible |
| P:System.Windows.FrameworkElement.DataContext | 2 | 8.7% | Binary Incompatible |
| M:System.Windows.Application.LoadComponent(System.Object,System.Uri) | 1 | 4.3% | Binary Incompatible |
| T:System.Uri | 1 | 4.3% | Behavioral Change |
| M:System.Uri.#ctor(System.String,System.UriKind) | 1 | 4.3% | Behavioral Change |
| T:System.Windows.Markup.IComponentConnector | 1 | 4.3% | Binary Incompatible |
| T:System.Windows.Controls.UserControl | 1 | 4.3% | Binary Incompatible |
| M:System.Windows.Application.Run | 1 | 4.3% | Binary Incompatible |
| T:System.Windows.StartupEventArgs | 1 | 4.3% | Binary Incompatible |
| M:System.Windows.Application.OnStartup(System.Windows.StartupEventArgs) | 1 | 4.3% | Binary Incompatible |
| M:System.Windows.Application.#ctor | 1 | 4.3% | Binary Incompatible |

## Projects Relationship Graph

Legend:
📦 SDK-style project
⚙️ Classic project

```mermaid
flowchart LR
    P1["<b>📦&nbsp;mvvmTemplate.csproj</b><br/><small>net6.0-windows</small>"]
    click P1 "#mvvmtemplatecsproj"

```

## Project Details

<a id="mvvmtemplatecsproj"></a>
### mvvmTemplate.csproj

#### Project Info

- **Current Target Framework:** net6.0-windows
- **Proposed Target Framework:** net10.0-windows
- **SDK-style**: True
- **Project Kind:** Wpf
- **Dependencies**: 0
- **Dependants**: 0
- **Number of Files**: 5
- **Number of Files with Incidents**: 5
- **Lines of Code**: 148
- **Estimated LOC to modify**: 23+ (at least 15.5% of the project)

#### Dependency Graph

Legend:
📦 SDK-style project
⚙️ Classic project

```mermaid
flowchart TB
    subgraph current["mvvmTemplate.csproj"]
        MAIN["<b>📦&nbsp;mvvmTemplate.csproj</b><br/><small>net6.0-windows</small>"]
        click MAIN "#mvvmtemplatecsproj"
    end

```

### API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 21 | High - Require code changes |
| 🟡 Source Incompatible | 0 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 2 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 64 |  |
| ***Total APIs Analyzed*** | ***87*** |  |

#### Project Technologies and Features

| Technology | Issues | Percentage | Migration Path |
| :--- | :---: | :---: | :--- |
| WPF (Windows Presentation Foundation) | 6 | 26.1% | WPF APIs for building Windows desktop applications with XAML-based UI that are available in .NET on Windows. WPF provides rich desktop UI capabilities with data binding and styling. Enable Windows Desktop support: Option 1 (Recommended): Target net9.0-windows; Option 2: Add <UseWindowsDesktop>true</UseWindowsDesktop>. |

