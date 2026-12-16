# .NET 10.0 Upgrade Plan - mvvmTemplate Solution

## Table of Contents

- [Executive Summary](#executive-summary)
- [Migration Strategy](#migration-strategy)
- [Detailed Dependency Analysis](#detailed-dependency-analysis)
- [Project-by-Project Plans](#project-by-project-plans)
  - [mvvmTemplate.csproj](#mvvmtemplatecsproj)
- [Package Update Reference](#package-update-reference)
- [Breaking Changes Catalog](#breaking-changes-catalog)
- [Testing & Validation Strategy](#testing--validation-strategy)
- [Risk Management](#risk-management)
- [Complexity & Effort Assessment](#complexity--effort-assessment)
- [Source Control Strategy](#source-control-strategy)
- [Success Criteria](#success-criteria)

---

## Executive Summary

### Scenario Description

Upgrade the **mvvmTemplate** WPF application from **.NET 6.0** to **.NET 10.0 (Long Term Support)**.

### Scope

**Projects Affected**: 1 project
- `mvvmTemplate.csproj` (WPF application, SDK-style)

**Current State**:
- Target Framework: `net6.0-windows`
- Total Lines of Code: 148
- NuGet Packages: 2 packages
- API Issues: 23 issues (21 binary incompatible, 2 behavioral changes)

**Target State**:
- Target Framework: `net10.0-windows`
- Updated Packages: 1 package requires update (`Microsoft.Extensions.Hosting` 7.0.0 → 10.0.5)
- Resolved API Issues: All 23 API compatibility issues addressed

### Selected Strategy

**All-At-Once Strategy** - Single project upgraded in one atomic operation.

**Rationale**: 
- Single standalone project with no dependencies
- Low complexity (148 LOC, 🟢 Low difficulty rating)
- All packages have clear upgrade paths
- WPF application with well-defined API migration patterns
- No intermediate states needed

### Discovered Metrics

| Metric | Value |
| :--- | :---: |
| Total Projects | 1 |
| Dependency Depth | 0 (standalone) |
| High-Risk Projects | 0 |
| Security Vulnerabilities | 0 |
| Total LOC | 148 |
| Estimated LOC to Modify | 23+ (15.5%) |
| NuGet Package Updates | 1 of 2 |

### Complexity Classification

**SIMPLE SOLUTION**
- Single project, no dependencies
- Small codebase
- Clear upgrade path
- No security concerns
- Low estimated code impact

### Expected Remaining Iterations

**Total Iterations**: 6 iterations
- Phase 1: Discovery & Classification (✅ Complete)
- Phase 2: Foundation (3 iterations)
- Phase 3: Detail Generation (2 iterations - fast batch approach)

### Critical Issues

**None** - This is a straightforward upgrade with:
- No blocking dependencies
- No security vulnerabilities  
- Compatible packages with clear upgrade paths
- Well-documented WPF API migration patterns

---

## Migration Strategy

### Approach Selection

**Selected Approach**: **All-At-Once Strategy**

**Justification**:
- ✅ Single project (well below 5-project threshold)
- ✅ Zero dependency complexity
- ✅ Small codebase (148 LOC)
- ✅ Low difficulty rating (🟢)
- ✅ Clear package upgrade path
- ✅ No security vulnerabilities requiring staged remediation
- ✅ WPF framework with stable migration patterns

**Alternative Considered**: Incremental migration - **Not applicable** for single-project solutions.

### All-At-Once Strategy Rationale

This upgrade represents the ideal scenario for All-At-Once strategy:
- **Atomic Operation**: All changes applied simultaneously in single coordinated operation
- **No Intermediate States**: Project transitions directly from net6.0-windows to net10.0-windows
- **Unified Testing**: Single comprehensive validation pass after all changes applied
- **Fastest Completion**: No multi-phase coordination or multi-targeting complexity

### Dependency-Based Ordering

**Not Applicable** - Single project has no dependencies to order.

**Execution Sequence**:
1. Update project file (`TargetFramework` property)
2. Update package reference (`Microsoft.Extensions.Hosting`)
3. Restore dependencies
4. Build solution to identify compilation errors
5. Fix all API compatibility issues discovered
6. Rebuild and verify success

### Parallel vs Sequential Execution

**Sequential execution within single task** - All operations combined into one atomic upgrade task:
- Project file update
- Package update  
- Dependency restoration
- Build + compilation error fixes
- Verification

**Rationale**: Operations are interdependent and cannot be meaningfully separated. You cannot validate project file changes without updating packages, cannot identify API issues without building, and cannot verify fixes without rebuilding.

### Phase Definitions

**Phase 0: Preparation** (if applicable)
- Verify .NET 10.0 SDK installed
- No global.json detected - skip validation

**Phase 1: Atomic Upgrade**
- **Scope**: All project and package updates
- **Operations**: 
  - Update `mvvmTemplate.csproj` to `net10.0-windows`
  - Update `Microsoft.Extensions.Hosting` to `10.0.5`
  - Restore dependencies
  - Build and fix all API compatibility issues
- **Deliverable**: Project builds with 0 errors, 0 warnings

**Phase 2: Validation**
- **Scope**: Functional verification
- **Operations**: Manual application testing (no automated test project detected)
- **Deliverable**: Application launches and functions correctly

### Risk Management Approach

**Low-Risk Profile**: 
- Small code surface area (148 LOC)
- Well-documented API changes (WPF framework stable across .NET versions)
- Single point of change
- Fast rollback capability (revert project file and packages.lock.json if created)

**Mitigation**: All changes applied atomically - either entire upgrade succeeds or can be rolled back completely.

---

## Detailed Dependency Analysis

### Dependency Graph Summary

**Single Standalone Project**

```mermaid
flowchart TB
    P1["📦 mvvmTemplate.csproj<br/><small>net6.0-windows → net10.0-windows</small>"]
    style P1 fill:#90EE90
```

**Legend**:
- 📦 SDK-style project
- 🟢 Green fill = Low complexity

### Project Groupings by Migration Phase

**Phase 1: Atomic Upgrade** (All-At-Once)
- `mvvmTemplate.csproj` - WPF application (standalone, no dependencies)

**No additional phases required** - single project upgrade.

### Critical Path

**Simplest Path**: Single project with no dependencies or dependants.

1. Update `mvvmTemplate.csproj` target framework
2. Update `Microsoft.Extensions.Hosting` package
3. Address WPF API compatibility issues
4. Build and validate

**No blocking dependencies** - project can be upgraded independently.

### Circular Dependencies

**None** - Single project with no project-to-project dependencies.

---

## Project-by-Project Plans

### mvvmTemplate.csproj

**Current State**:
- Target Framework: `net6.0-windows`
- Project Type: WPF Application (SDK-style)
- Lines of Code: 148
- Dependencies: 0 project dependencies
- Dependants: 0 projects depend on this
- NuGet Packages: 2 packages
  - `CommunityToolkit.Mvvm` 8.2.2
  - `Microsoft.Extensions.Hosting` 7.0.0

**Target State**:
- Target Framework: `net10.0-windows`
- Updated Packages:
  - `CommunityToolkit.Mvvm` 8.2.2 (no update needed - compatible)
  - `Microsoft.Extensions.Hosting` 10.0.5

#### Migration Steps

##### 1. Prerequisites

**Verify .NET 10.0 SDK Installation**:
```powershell
dotnet --list-sdks
```
Expected: `10.0.xxx` listed

If not installed, download from: https://dotnet.microsoft.com/download/dotnet/10.0

**No global.json detected** - SDK version validation not required.

##### 2. Technology/Framework Update

**Update `mvvmTemplate.csproj`**:

Change the `TargetFramework` element:
```xml
<TargetFramework>net10.0-windows</TargetFramework>
```

**Current**:
```xml
<TargetFramework>net6.0-windows</TargetFramework>
```

**File Location**: `N:\data\WPF\mvvmDITemplate\mvvmTemplate.csproj`

##### 3. Package/Module/Dependency Updates

| Package | Current Version | Target Version | Reason |
| :--- | :---: | :---: | :--- |
| Microsoft.Extensions.Hosting | 7.0.0 | 10.0.5 | Align with .NET 10.0 framework; includes bug fixes and performance improvements |
| CommunityToolkit.Mvvm | 8.2.2 | 8.2.2 | ✅ Compatible with .NET 10.0 - no update required |

**Update Command**:
```powershell
dotnet add package Microsoft.Extensions.Hosting --version 10.0.5
```

Or manually update `mvvmTemplate.csproj`:
```xml
<PackageReference Include="Microsoft.Extensions.Hosting" Version="10.0.5" />
```

##### 4. Expected Breaking Changes

**4.1 WPF API Binary Incompatibilities** (21 instances)

All detected WPF API issues are **binary incompatibilities** - the APIs exist in .NET 10 but require recompilation. No code changes needed for these:

**Core WPF Types**:
- `System.Windows.Application` (2 instances)
- `System.Windows.Window` (2 instances + 2 constructor calls)
- `System.Windows.Controls.UserControl` (1 type + 2 constructor calls)
- `System.Windows.Controls.ContentControl.Content` property (2 instances)
- `System.Windows.FrameworkElement.DataContext` property (2 instances)
- `System.Windows.Markup.IComponentConnector` (1 instance)
- `System.Windows.StartupEventArgs` (1 instance)

**Expected Resolution**: These will resolve automatically after recompilation with .NET 10 SDK. No code modifications required.

**4.2 Behavioral Changes** (2 instances)

**System.Uri Constructor Behavior**:
- **API**: `System.Uri.#ctor(System.String,System.UriKind)` (1 instance)
- **Type**: `System.Uri` (1 instance)
- **Impact**: Low - URI parsing behavior may differ slightly in edge cases
- **Action**: Test application startup and any URI-based navigation to ensure expected behavior

**Likely Affected Code**:
```csharp
// In App.xaml.g.cs or MainView.xaml.g.cs (generated code)
new Uri("Views/MainView.xaml", UriKind.Relative)
```

**Verification**: Ensure XAML resources load correctly after upgrade.

##### 5. Code Modifications

**5.1 Automatic Updates** (No Manual Changes Required)

The following will be automatically handled by recompilation:
- All 21 binary incompatibility issues (WPF framework APIs)
- Generated XAML code-behind files (`.g.cs` files regenerated during build)

**5.2 Verification Areas** (No Changes Expected, But Review)

Files to verify after build:
1. **App.xaml.cs** - Application startup logic
2. **MainWindow.xaml.cs** - Main window initialization
3. **MainView.xaml.cs** - User control initialization
4. **Generated files** - `*.g.cs` files in `obj/` folder (auto-regenerated)

**5.3 Configuration Updates**

**Not Applicable** - No `appsettings.json`, `app.config`, or other configuration files detected that require updates.

**5.4 XAML Files**

**No changes expected** - XAML syntax remains compatible across .NET 6 to .NET 10.

Verify these files compile and render correctly:
- `App.xaml`
- `MainWindow.xaml`
- `Views/MainView.xaml`

##### 6. Testing Strategy

**6.1 Unit Tests**

**Not Applicable** - No test project detected in solution.

**6.2 Integration/Manual Tests**

Perform the following manual validation after upgrade:

| Test Scenario | Expected Result | Verification Method |
| :--- | :--- | :--- |
| **Application Launch** | Application starts without errors | Run executable from bin/Debug/net10.0-windows/ |
| **Main Window Display** | Main window renders correctly | Visual inspection of UI |
| **MainView Rendering** | User control displays as expected | Navigate to/display MainView |
| **DataContext Binding** | Data binding works correctly | Test any ViewModel bindings |
| **Application Shutdown** | Application closes cleanly | Close window, verify no errors |

**6.3 Performance Validation**

**Expected**: No performance degradation. .NET 10 includes performance improvements over .NET 6.

**If Needed**: Profile application startup time and memory usage.

##### 7. Validation Checklist

- [ ] .NET 10.0 SDK installed and verified
- [ ] `mvvmTemplate.csproj` `TargetFramework` updated to `net10.0-windows`
- [ ] `Microsoft.Extensions.Hosting` updated to version `10.0.5`
- [ ] `dotnet restore` completes successfully
- [ ] Project builds without errors (`dotnet build`)
- [ ] Project builds without warnings
- [ ] Application launches successfully
- [ ] Main window renders correctly
- [ ] MainView displays as expected
- [ ] Data binding functions correctly (if applicable)
- [ ] Application closes cleanly
- [ ] No runtime exceptions in Event Viewer or debug output

#### Risk Assessment

**Project-Specific Risk**: 🟢 **LOW**

**Mitigating Factors**:
- Small, well-structured WPF application
- Modern SDK-style project
- Only 1 package requiring update
- All API issues are recompilation-related (no code changes)
- No complex dependencies or integration points

---

## Package Update Reference

### Overview

**Total Packages**: 2
- ✅ Compatible (no update): 1 package
- 🔄 Update Required: 1 package

### Package Update Matrix

| Package | Current | Target | Projects Affected | Update Reason | Category |
| :--- | :---: | :---: | :---: | :--- | :--- |
| Microsoft.Extensions.Hosting | 7.0.0 | 10.0.5 | mvvmTemplate.csproj | Framework alignment; includes bug fixes and performance improvements | Common |
| CommunityToolkit.Mvvm | 8.2.2 | 8.2.2 | mvvmTemplate.csproj | ✅ Compatible - no update required | Common |

### Update Details

#### Microsoft.Extensions.Hosting

**Current Version**: 7.0.0  
**Target Version**: 10.0.5  
**Projects Affected**: mvvmTemplate.csproj (1 project)

**Update Reason**: 
- Align with .NET 10.0 framework version
- Includes performance improvements and bug fixes from versions 8.x, 9.x, 10.x
- Ensures full compatibility with .NET 10 runtime

**Breaking Changes**: None expected - Microsoft.Extensions.Hosting maintains backward compatibility

**Update Command**:
```powershell
dotnet add package Microsoft.Extensions.Hosting --version 10.0.5
```

**Verification**: Build succeeds after package update

#### CommunityToolkit.Mvvm

**Current Version**: 8.2.2  
**Target Version**: 8.2.2 (no change)

**Status**: ✅ Compatible with .NET 10.0

**Rationale**: 
- CommunityToolkit.Mvvm 8.2.2 targets `netstandard2.0` and `netstandard2.1`
- Fully compatible with .NET 10.0
- No update required

**Action**: No changes needed

---

## Breaking Changes Catalog

### Overview

**Total API Issues**: 23
- 🔴 Binary Incompatible: 21 (91.3%)
- 🔵 Behavioral Change: 2 (8.7%)

### Understanding Binary Incompatibility

**Binary incompatible** APIs in this context mean:
- The APIs exist in both .NET 6 and .NET 10
- The APIs have the same signature and behavior
- **Recompilation required** to work with new runtime
- **No code changes needed** - just rebuild the project

These are **not** breaking changes requiring code modifications.

---

### Category 1: WPF Framework APIs (Binary Incompatible)

**Impact**: 🟢 **LOW** - Resolved by recompilation, no code changes required

#### Affected APIs

| API | Occurrences | Type | Resolution |
| :--- | :---: | :--- | :--- |
| `System.Windows.Application` | 2 | Class | Recompile |
| `System.Windows.Application.#ctor` | 1 | Constructor | Recompile |
| `System.Windows.Application.OnStartup` | 1 | Method | Recompile |
| `System.Windows.Application.Run` | 1 | Method | Recompile |
| `System.Windows.Application.LoadComponent` | 1 | Method | Recompile |
| `System.Windows.Window` | 2 | Class | Recompile |
| `System.Windows.Window.#ctor` | 2 | Constructor | Recompile |
| `System.Windows.Window.Show` | 2 | Method | Recompile |
| `System.Windows.Controls.UserControl` | 1 | Class | Recompile |
| `System.Windows.Controls.UserControl.#ctor` | 2 | Constructor | Recompile |
| `System.Windows.Controls.ContentControl.Content` | 2 | Property | Recompile |
| `System.Windows.FrameworkElement.DataContext` | 2 | Property | Recompile |
| `System.Windows.Markup.IComponentConnector` | 1 | Interface | Recompile |
| `System.Windows.StartupEventArgs` | 1 | Class | Recompile |

**Total**: 21 instances across 14 distinct APIs

#### Affected Files

Based on assessment, these issues appear in:
1. **App.xaml.cs** - Application class usage
2. **App.xaml.g.cs** (generated) - LoadComponent, IComponentConnector
3. **MainWindow.xaml.cs** - Window class usage
4. **MainWindow.xaml.g.cs** (generated) - Window initialization
5. **MainView.xaml.cs** - UserControl class usage
6. **MainView.xaml.g.cs** (generated) - UserControl initialization

**Action Required**: None - files will be automatically regenerated and recompiled during build.

---

### Category 2: System.Uri Behavioral Changes

**Impact**: 🟡 **MEDIUM** - Requires runtime testing, unlikely to cause issues

#### API Details

**API**: `System.Uri` constructor and type  
**Occurrences**: 2 instances  
**Change Type**: 🔵 Behavioral Change

**Specific Constructor**: `System.Uri.#ctor(System.String, System.UriKind)`

#### What Changed

Between .NET 6 and .NET 10, `System.Uri` parsing behavior may have subtle differences in edge cases:
- More strict validation for malformed URIs
- Different handling of relative vs absolute URI resolution
- Enhanced security checks for potentially malicious URI patterns

#### Likely Affected Code

```csharp
// Typically found in generated XAML code-behind (*.g.cs files)
System.Uri resourceLocator = new System.Uri("Views/MainView.xaml", System.UriKind.Relative);
Application.LoadComponent(this, resourceLocator);
```

**Expected Location**: 
- `App.xaml.g.cs` - Application resource loading
- `MainView.xaml.g.cs` - UserControl resource loading

#### Required Action

**Verification Testing**:
1. Launch application and verify it starts without exceptions
2. Confirm all XAML views load correctly (MainWindow, MainView)
3. Check Visual Studio Output window for URI-related warnings
4. Test any custom navigation logic (if present)

**Expected Result**: No issues - relative XAML URIs are well-formed and will parse identically

**If Issues Occur** (unlikely):
- Review exception stack trace for URI parsing errors
- Verify XAML file paths match Uri strings exactly
- Check for custom Uri construction logic outside generated code

---

### Breaking Changes Summary by Severity

| Severity | Count | Action Required | Expected Effort |
| :--- | :---: | :--- | :--- |
| 🔴 High (Code Changes Required) | 0 | None | None |
| 🟡 Medium (Testing Required) | 2 | Runtime testing of URI behavior | Low |
| 🟢 Low (Recompilation Only) | 21 | Rebuild project | Minimal |

**Total**: 23 compatibility issues, **0 require code changes**

---

### Migration Guidance by Technology

#### WPF (Windows Presentation Foundation)

**Technology Status**: ✅ Fully supported in .NET 10.0

**Migration Path**: 
- Target `net10.0-windows` (recommended)
- Alternative: Add `<UseWindowsDesktop>true</UseWindowsDesktop>` (not needed for `-windows` TFM)

**Known Issues**: None for this project

**Best Practices**:
- Verify XAML designers work in Visual Studio after upgrade
- Test data binding with complex ViewModels (if applicable)
- Validate resource dictionaries and styles render correctly

**Reference Documentation**:
- [WPF on .NET 10 Overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/)
- [Breaking Changes in .NET 10](https://learn.microsoft.com/en-us/dotnet/core/compatibility/10.0)

---

### Post-Upgrade Validation Checklist

Use this checklist to verify all breaking changes are addressed:

- [ ] Project builds successfully with .NET 10 SDK
- [ ] No compiler errors related to WPF APIs
- [ ] No compiler warnings about obsolete APIs
- [ ] Application launches without exceptions
- [ ] All XAML views load correctly (MainWindow, MainView)
- [ ] No URI parsing errors in Output window
- [ ] Data binding works as expected
- [ ] Application closes cleanly without errors

---

## Testing & Validation Strategy

### Overview

**Testing Approach**: Manual validation (no automated test projects detected)

**Validation Levels**:
1. **Compilation Validation** - Verify project builds successfully
2. **Runtime Validation** - Verify application executes correctly
3. **Functional Validation** - Verify UI and behavior work as expected

---

### Phase-by-Phase Testing

#### Phase 0: Pre-Upgrade Baseline

**Before starting upgrade**, establish baseline:

1. **Build Verification**:
   ```powershell
   dotnet build --configuration Release
   ```
   Expected: Build succeeds with 0 errors

2. **Runtime Verification**:
   - Launch application from `bin/Release/net6.0-windows/`
   - Document current behavior for comparison

3. **Take Screenshots** (optional but recommended):
   - Main window initial state
   - MainView display
   - Any error-free application behavior

**Purpose**: Establish "known good" state for post-upgrade comparison

---

#### Phase 1: Post-Upgrade Validation

**After atomic upgrade** (project file + package updates + build):

##### 1. Compilation Testing

**Build Verification**:
```powershell
cd N:\data\WPF\mvvmDITemplate
dotnet restore
dotnet build --configuration Debug
dotnet build --configuration Release
```

**Success Criteria**:
- ✅ Restore completes without errors
- ✅ Debug build succeeds with 0 errors, 0 warnings
- ✅ Release build succeeds with 0 errors, 0 warnings
- ✅ Output folder `bin/Debug/net10.0-windows/` contains executable

**Failure Response**:
- Review compiler errors systematically
- Check Breaking Changes Catalog for guidance
- Verify package versions are correct

##### 2. Smoke Tests (Quick Validation)

**Application Launch Test**:
```powershell
# From project directory
.\bin\Debug\net10.0-windows\mvvmTemplate.exe
```

**Success Criteria**:
- ✅ Application launches without exceptions
- ✅ Main window appears on screen
- ✅ No error dialogs displayed
- ✅ No exceptions in Visual Studio Output window

**Check Output Window** for:
- URI parsing warnings
- Resource loading errors
- Binding failures

##### 3. Comprehensive Validation

**UI Rendering Tests**:

| Component | Test Action | Expected Result | Status |
| :--- | :--- | :--- | :---: |
| **MainWindow** | Launch application | Window displays correctly | ☐ |
| **MainView** | Navigate to/display MainView | UserControl renders correctly | ☐ |
| **Window Chrome** | Inspect title bar, borders | Native Windows theme applied | ☐ |
| **Layout** | Resize window | Controls resize/reflow properly | ☐ |

**Functional Tests**:

| Feature | Test Action | Expected Result | Status |
| :--- | :--- | :--- | :---: |
| **Application Startup** | Run executable | App starts within 3 seconds | ☐ |
| **DataContext Binding** | Verify ViewModel connection | Data displays if bound | ☐ |
| **Window Close** | Click X button | App closes cleanly, no crashes | ☐ |
| **Command Execution** | Test any MVVM commands | Commands execute correctly | ☐ |

**Performance Tests** (optional):

| Metric | Measurement | Comparison | Status |
| :--- | :--- | :--- | :---: |
| **Startup Time** | Time from launch to window display | Similar to .NET 6 or faster | ☐ |
| **Memory Usage** | Working set after launch | Similar to .NET 6 baseline | ☐ |
| **Responsiveness** | UI interaction lag | No degradation vs .NET 6 | ☐ |

##### 4. URI Behavior Validation

**Specific Test for System.Uri Behavioral Change**:

1. **Launch Application**: Verify no URI parsing exceptions
2. **Check Output Window**: Look for warnings like:
   - "Could not load resource"
   - "URI format exception"
3. **Verify XAML Loading**: All views render correctly

**Expected**: No issues (XAML URIs are well-formed)

**If Issues Occur**:
- Note exact exception message
- Identify which XAML resource failed to load
- Review generated `.g.cs` files for Uri construction

---

### Validation Checklist (Complete Before Sign-Off)

#### Build & Compilation
- [ ] `dotnet restore` completes successfully
- [ ] Debug build succeeds with 0 errors
- [ ] Release build succeeds with 0 errors
- [ ] No compiler warnings (or acceptable warnings documented)
- [ ] Output directory contains all expected files

#### Runtime & Stability
- [ ] Application launches without exceptions
- [ ] No errors in Visual Studio Output window
- [ ] No errors in Windows Event Viewer (Application log)
- [ ] Application closes cleanly without crashes

#### UI & Functionality
- [ ] Main window renders correctly
- [ ] MainView displays as expected
- [ ] All XAML views load without resource errors
- [ ] Data binding works (if ViewModels present)
- [ ] Commands execute correctly (if implemented)
- [ ] Window resizing works properly

#### Performance
- [ ] Startup time acceptable (similar to .NET 6)
- [ ] Memory usage reasonable
- [ ] UI responsiveness maintained

#### Breaking Changes Verification
- [ ] All 21 WPF API binary incompatibilities resolved by recompilation
- [ ] System.Uri behavioral changes cause no issues
- [ ] No unexpected API deprecation warnings

---

### Testing Best Practices

**1. Test in Clean Environment**:
- Delete `bin/` and `obj/` folders before final validation build
- Run `dotnet clean` followed by `dotnet build`

**2. Test Both Configurations**:
- Debug build (includes symbols, easier to troubleshoot)
- Release build (optimized, matches production)

**3. Visual Studio vs Command Line**:
- Build from command line (`dotnet build`) to verify tooling independence
- Build from Visual Studio to verify IDE integration

**4. Document Issues**:
- Screenshot any unexpected behavior
- Copy full exception stack traces
- Note steps to reproduce any problems

**5. Regression Testing**:
- Compare behavior to pre-upgrade baseline
- Verify existing functionality still works
- Test edge cases if application has known quirks

---

### Validation Sign-Off

**Completed By**: _______________  
**Date**: _______________  
**Build Configuration Tested**: ☐ Debug  ☐ Release  
**All Tests Passed**: ☐ Yes  ☐ No (see issues below)

**Issues Encountered** (if any):
```
[Document any problems found during validation]
```

**Approval to Deploy**: ☐ Approved  ☐ Needs Work

---

## Risk Management

### High-Level Risk Assessment

**Overall Risk Level**: 🟢 **LOW**

**Risk Factors**:
- ✅ Single project (minimal coordination risk)
- ✅ Small codebase (148 LOC - easy to review and test)
- ✅ Low estimated code impact (23+ LOC, 15.5%)
- ✅ No security vulnerabilities
- ✅ Compatible packages (1 of 2 requires update)
- ✅ Stable framework migration (WPF well-supported in .NET 10)
- ✅ SDK-style project (modern tooling support)

### Risk Categories

| Risk Area | Level | Description | Mitigation |
| :--- | :---: | :--- | :--- |
| **Dependency Conflicts** | 🟢 Low | Only 1 package update required | Test build after package update |
| **API Breaking Changes** | 🟡 Medium | 21 binary incompatible APIs | Use breaking changes catalog; test all WPF UI interactions |
| **Build Failures** | 🟢 Low | Small codebase, clear error messages | Address compilation errors systematically |
| **Runtime Behavior Changes** | 🟢 Low | 2 behavioral changes (System.Uri constructor) | Manual testing of application startup and navigation |
| **Rollback Complexity** | 🟢 Low | Single project, atomic changes | Revert project file changes (no Git detected) |

### Security Vulnerabilities

**None Detected** - No packages flagged with security vulnerabilities in assessment.

### Contingency Plans

| Scenario | Likelihood | Impact | Response |
| :--- | :---: | :---: | :--- |
| **Package incompatibility** | Low | Medium | Fall back to compatible package version; research alternative packages |
| **API removal with no replacement** | Very Low | High | Search for community workarounds; consider maintaining legacy implementation |
| **WPF rendering issues** | Low | Medium | Test on multiple Windows versions; validate XAML rendering |
| **Performance degradation** | Very Low | Low | Profile application; optimize hot paths if needed |

### Rollback Strategy

**No Git Repository Detected** - Manual file-based rollback:

1. **Before Starting**:
   - Create backup copy of `mvvmTemplate.csproj`
   - Document current package versions

2. **Rollback Steps** (if needed):
   - Restore original `mvvmTemplate.csproj` from backup
   - Delete `bin/` and `obj/` directories
   - Run `dotnet restore` to restore original packages
   - Rebuild solution

3. **Verification**:
   - Application builds successfully
   - Application launches and functions as before upgrade

**Recommendation**: Consider initializing Git repository for better version control during future upgrades.

---

## Complexity & Effort Assessment

### Solution-Level Complexity

**Overall Complexity**: 🟢 **LOW**

**Factors**:
- Single standalone project
- Small codebase (148 LOC)
- Modern SDK-style project format
- Clear upgrade path
- Well-documented WPF framework

### Per-Project Complexity

| Project | Complexity | LOC | Files | Packages | API Issues | Risk | Rationale |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :--- |
| mvvmTemplate.csproj | 🟢 Low | 148 | 5 | 2 | 23 | 🟢 Low | Small WPF app; 1 package update; standard API changes |

### Phase Complexity Assessment

**Phase 1: Atomic Upgrade**
- **Complexity**: 🟢 Low
- **Scope**: Update 1 project file, 1 package, fix API issues
- **Dependencies**: None
- **Coordination**: Not required (single project)

**Phase 2: Validation**
- **Complexity**: 🟢 Low
- **Scope**: Manual application testing
- **Dependencies**: Phase 1 completion

### Resource Requirements

**Skills Required**:
- .NET development experience (intermediate level)
- WPF familiarity (basic understanding of XAML and code-behind)
- NuGet package management knowledge

**Parallel Capacity**:
- Not applicable (single project)

**Estimated Relative Complexity**:
- 🟢 **Low** - Straightforward upgrade suitable for developer with moderate .NET experience
- Expected smooth migration with minimal unexpected issues
- Standard WPF API patterns well-documented

---

## Source Control Strategy

### Current State

**No Git Repository Detected** - This solution is not currently under version control.

---

### Recommended Approach

#### Option 1: Initialize Git Repository (Strongly Recommended)

**Benefits**:
- Track all changes made during upgrade
- Easy rollback if issues arise
- Clear history of what was modified
- Enables code review and collaboration

**Steps to Initialize**:

```powershell
# Navigate to solution directory
cd N:\data\WPF\mvvmDITemplate

# Initialize Git repository
git init

# Create .gitignore for .NET projects
# Download standard .NET gitignore or create manually
curl -o .gitignore https://raw.githubusercontent.com/github/gitignore/main/VisualStudio.gitignore

# Initial commit (before upgrade)
git add .
git commit -m "Initial commit - pre-.NET 10 upgrade (net6.0-windows)"

# Create upgrade branch
git checkout -b upgrade/dotnet10

# [Perform upgrade steps]

# Commit upgrade changes
git add mvvmTemplate.csproj
git commit -m "Upgrade to .NET 10.0: Update target framework and packages"

# After successful validation
git checkout main
git merge upgrade/dotnet10
```

**Advantages**:
- Professional version control workflow
- Safe experimentation on feature branch
- Easy rollback to pre-upgrade state
- Detailed history of changes

---

#### Option 2: Manual File Backup (Fallback)

If Git initialization is not feasible, use manual backup approach:

**Before Starting Upgrade**:

1. **Create Backup Folder**:
   ```powershell
   mkdir N:\data\WPF\mvvmDITemplate_BACKUP_NET6
   ```

2. **Copy Critical Files**:
   ```powershell
   # Backup project file
   copy mvvmTemplate.csproj mvvmTemplate.csproj.net6.backup

   # Backup entire project (optional but recommended)
   xcopy /E /I /H /Y N:\data\WPF\mvvmDITemplate N:\data\WPF\mvvmDITemplate_BACKUP_NET6
   ```

3. **Document Current State**:
   - Note current package versions
   - Screenshot working application
   - Save build output log

**During Upgrade**:
- Work directly in original folder
- Create incremental backups at key milestones (optional)

**Rollback Process** (if needed):
```powershell
# Restore project file
copy mvvmTemplate.csproj.net6.backup mvvmTemplate.csproj

# Or restore entire project
xcopy /E /I /H /Y N:\data\WPF\mvvmDITemplate_BACKUP_NET6 N:\data\WPF\mvvmDITemplate

# Clean build artifacts
rmdir /S /Q bin
rmdir /S /Q obj

# Restore packages
dotnet restore
```

**Disadvantages**:
- No detailed change tracking
- Coarse-grained rollback only
- Manual process prone to errors

---

### Commit Strategy (If Using Git)

#### Recommended Commit Sequence

**1. Pre-Upgrade Baseline**:
```bash
git commit -m "Initial commit - pre-.NET 10 upgrade (net6.0-windows)"
```

**2. Atomic Upgrade Commit**:
```bash
git add mvvmTemplate.csproj
git commit -m "Upgrade to .NET 10.0: Update TargetFramework to net10.0-windows and Microsoft.Extensions.Hosting to 10.0.5"
```

Include in this commit:
- `mvvmTemplate.csproj` (TargetFramework and package version changes)

**Exclude from commits**:
- `bin/` and `obj/` folders (build artifacts)
- `.vs/` folder (Visual Studio cache)
- User-specific files (`*.user`, `*.suo`)

**3. Post-Build Verification Commit** (if any fixes needed):
```bash
git commit -m "Fix [specific issue] discovered during .NET 10 build validation"
```

**4. Final Validation Commit**:
```bash
git commit -m ".NET 10 upgrade complete - all validation tests passed"
```

#### Commit Message Format

Use clear, descriptive commit messages:

**Good Examples**:
- ✅ `"Upgrade to .NET 10.0: Update target framework and packages"`
- ✅ `"Fix System.Uri usage in MainView initialization"`
- ✅ `"Update Microsoft.Extensions.Hosting from 7.0.0 to 10.0.5"`

**Poor Examples**:
- ❌ `"Update stuff"`
- ❌ `"WIP"`
- ❌ `"Fix"`

---

### Branching Strategy (If Using Git)

#### Recommended: Feature Branch Approach

```
main (net6.0-windows)
 │
 └─── upgrade/dotnet10 (working branch)
       │
       └─── [all upgrade commits]
       │
       └─── [validation complete]
       │
       └─── merge back to main (net10.0-windows)
```

**Branch Naming**: `upgrade/dotnet10`

**Workflow**:
1. Create branch from `main`
2. Perform all upgrade work on branch
3. Validate thoroughly
4. Merge to `main` only after validation passes
5. Tag the merge commit: `git tag v1.0-net10.0`

**Advantage**: Main branch remains stable, upgrade can be abandoned if needed

---

### All-At-Once Strategy Source Control Guidance

**Single Atomic Commit Approach** (Recommended for this upgrade):

Since this is a simple, single-project upgrade with minimal changes:

1. **One Commit for All Changes**:
   - Update `mvvmTemplate.csproj` (TargetFramework + package)
   - Commit both changes together
   - Message: `"Upgrade to .NET 10.0: Atomic update of target framework and packages"`

**Rationale**:
- Changes are interdependent (framework + package must match)
- Small change surface (1 file modified)
- Easier rollback (single commit to revert)
- Clear atomic unit of work

**Alternative Multi-Commit Approach** (if preferred):
1. Commit: Update TargetFramework
2. Commit: Update package versions
3. Commit: Any post-build fixes

Use this if you want more granular history, but it's not necessary for this simple upgrade.

---

### Review and Merge Process

**No Formal Review Required** (single developer):
- Self-review changes before committing
- Verify diff shows only intended changes
- Ensure no accidental inclusions (e.g., `bin/` folder)

**If Team Environment**:
- Create Pull Request from `upgrade/dotnet10` to `main`
- Review checklist:
  - [ ] TargetFramework updated correctly
  - [ ] Package versions appropriate for .NET 10
  - [ ] No unintended file changes
  - [ ] Build succeeds
  - [ ] Validation tests passed
- Require approval before merge
- Delete feature branch after merge

---

### Post-Upgrade Source Control Actions

**After Successful Merge**:

1. **Tag Release**:
   ```bash
   git tag -a v1.0-net10.0 -m "Release: Upgraded to .NET 10.0 LTS"
   git push origin v1.0-net10.0
   ```

2. **Update Documentation** (if README exists):
   - Note current .NET version
   - Update build instructions if needed
   - Document any new prerequisites

3. **Clean Up**:
   ```bash
   # Delete upgrade branch (after merge)
   git branch -d upgrade/dotnet10
   ```

4. **Backup to Remote** (if using remote repository):
   ```bash
   git push origin main
   git push origin --tags
   ```

---

### Rollback Scenarios

#### Scenario 1: Issues Found Before Commit

**Action**: Discard changes
```bash
git checkout -- mvvmTemplate.csproj
git clean -fd  # Remove any untracked files
```

#### Scenario 2: Issues Found After Commit (Before Merge)

**Action**: Reset branch
```bash
# Soft reset (keeps changes in working directory)
git reset --soft HEAD~1

# Or hard reset (discards all changes)
git reset --hard HEAD~1
```

#### Scenario 3: Issues Found After Merge to Main

**Action**: Revert merge commit
```bash
git revert -m 1 <merge-commit-hash>
```

Or restore from backup folder (if using manual backup approach).

---

### Summary

**Best Practice**: Initialize Git repository before starting upgrade.

**Minimum Viable Approach**: 
- Create manual backup of `mvvmTemplate.csproj`
- Perform upgrade
- Keep backup until validation complete
- Delete backup after successful production use

**Optimal Approach**:
- Initialize Git with .gitignore
- Create feature branch `upgrade/dotnet10`
- Make atomic commit with all changes
- Validate thoroughly
- Merge to main and tag release

---

## Success Criteria

### Technical Criteria

The .NET 10.0 upgrade is technically successful when:

#### 1. Framework Migration

- [ ] **Project file updated**: `mvvmTemplate.csproj` targets `net10.0-windows`
- [ ] **SDK detected**: `dotnet --version` shows .NET 10.0.x SDK active
- [ ] **Correct output folder**: Build produces `bin/Debug/net10.0-windows/` (not `net6.0-windows/`)

#### 2. Package Updates

- [ ] **Microsoft.Extensions.Hosting updated**: Version `10.0.5` in project file
- [ ] **CommunityToolkit.Mvvm retained**: Version `8.2.2` (confirmed compatible, no update needed)
- [ ] **No dependency conflicts**: `dotnet restore` completes without errors or warnings
- [ ] **All packages restored**: `obj/project.assets.json` references correct package versions

#### 3. Build Success

- [ ] **Clean build succeeds**: After deleting `bin/` and `obj/`, `dotnet build` completes successfully
- [ ] **Zero compilation errors**: Build output shows `0 Error(s)`
- [ ] **Zero warnings**: Build output shows `0 Warning(s)` (or acceptable warnings documented)
- [ ] **Debug configuration builds**: `dotnet build --configuration Debug` succeeds
- [ ] **Release configuration builds**: `dotnet build --configuration Release` succeeds

#### 4. API Compatibility

- [ ] **All 21 binary incompatibilities resolved**: WPF APIs recompile successfully
- [ ] **System.Uri behavioral change verified**: No URI parsing exceptions at runtime
- [ ] **No obsolete API warnings**: Compiler does not flag deprecated APIs
- [ ] **Generated code builds**: `*.g.cs` files regenerate and compile without errors

#### 5. Runtime Execution

- [ ] **Application launches**: Executable starts without exceptions
- [ ] **Main window displays**: UI renders correctly on screen
- [ ] **MainView renders**: UserControl displays as expected
- [ ] **No runtime exceptions**: Application runs without crashing
- [ ] **Clean shutdown**: Application closes without errors

#### 6. Security & Dependencies

- [ ] **No security vulnerabilities**: Updated packages have no known CVEs
- [ ] **Package signatures valid**: NuGet packages pass integrity checks (if enabled)
- [ ] **Compatible dependency graph**: No version conflicts in transitive dependencies

---

### Quality Criteria

The upgrade maintains or improves code quality:

#### 1. Code Quality

- [ ] **No code regressions**: Existing functionality works as before upgrade
- [ ] **No new technical debt**: Upgrade does not introduce workarounds or hacks
- [ ] **Idiomatic .NET 10 patterns**: Code uses current best practices (where applicable)
- [ ] **No disabled warnings**: All compiler warnings addressed, not suppressed

#### 2. Test Coverage

- [ ] **Manual testing complete**: All validation checklist items verified
- [ ] **No regressions found**: Application behavior matches pre-upgrade baseline
- [ ] **Edge cases tested**: URI parsing, window initialization, data binding verified
- [ ] **Performance acceptable**: Startup time and responsiveness maintained or improved

#### 3. Documentation

- [ ] **README updated** (if exists): Reflects .NET 10.0 requirement
- [ ] **Build instructions current**: Documents .NET 10 SDK prerequisite
- [ ] **Migration plan documented**: This plan.md file complete and accurate
- [ ] **Issues documented**: Any deviations from plan or unexpected issues noted

---

### Process Criteria

The upgrade follows best practices:

#### 1. Strategy Adherence

- [ ] **All-At-Once strategy followed**: Single atomic upgrade operation completed
- [ ] **Dependency order respected**: (N/A - single project, no dependencies)
- [ ] **No deviations from plan**: All steps in plan executed as specified
- [ ] **Breaking changes addressed**: All 23 API issues resolved or verified benign

#### 2. Source Control (If Applicable)

- [ ] **Changes committed**: Upgrade changes captured in version control
- [ ] **Commit message clear**: Describes what was upgraded and why
- [ ] **Branch strategy followed**: Feature branch used if Git initialized
- [ ] **Merge completed**: Upgrade changes merged to main branch after validation

#### 3. Validation Completed

- [ ] **Pre-upgrade baseline established**: Before state documented
- [ ] **Post-upgrade validation passed**: All tests in validation checklist completed
- [ ] **Sign-off documented**: Validation sign-off section completed
- [ ] **Rollback plan ready**: Backup or Git history available for rollback if needed

---

### Acceptance Criteria

**The upgrade is complete and ready for production when**:

✅ **All Technical Criteria met** (100% - no exceptions)  
✅ **All Quality Criteria met** (100% - no exceptions)  
✅ **All Process Criteria met** (or documented deviations approved)

---

### Sign-Off

**Upgrade Completed By**: _______________  
**Date**: _______________  
**All Success Criteria Met**: ☐ Yes  ☐ No (see notes)

**Notes** (if any criteria not met):
```
[Explain any deviations or incomplete criteria]
```

**Approval for Production Use**: ☐ Approved  ☐ Needs Work

---

### Post-Upgrade Monitoring

**First 24 Hours After Deployment**:
- [ ] Monitor Windows Event Viewer for .NET runtime errors
- [ ] Verify application launches consistently
- [ ] Check for any unexpected behavior reports
- [ ] Validate performance metrics (startup time, memory usage)

**First Week After Deployment**:
- [ ] Collect feedback from users (if applicable)
- [ ] Monitor for any edge cases not covered in testing
- [ ] Verify no degradation in stability
- [ ] Document any lessons learned

**Long-Term Success**:
- Application remains stable on .NET 10.0
- No critical bugs introduced by upgrade
- Performance maintained or improved
- Ready for future .NET updates (smooth upgrade path established)
