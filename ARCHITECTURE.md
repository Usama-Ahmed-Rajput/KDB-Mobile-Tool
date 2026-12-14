# Architecture — KDB MOBILE TOOL

## Solution Structure
`KDBMobileTool.sln` separates UI, business logic, hardware/OS infrastructure, and automated tests:

1. **`KDBMobileTool.Core`** (`net8.0`)
   - **Models**: `UsbDeviceInfo`, `LogEntry`, `ProtocolStatusInfo`, `AppSettings`, `NavigationSection`, `DeviceStatus`, `DeviceConnectionType`, `LogLevel`.
   - **Interfaces**: `IUsbDeviceDetector`, `IMobileDeviceClassifier`, `IDeviceManagerService`, `IAppLogger`, `IProcessRunner`, `IAdbService`, `IFastbootService`, `IDispatcherService`, `ISettingsService`.
   - **Services**: `DeviceManagerService` (thread-safe enumeration, arrival/removal synchronization, scan-race protection), `MobileDeviceClassifier`, `UsbIdParser`, `WindowStateCoordinator`.
   - **ViewModels**: `MainViewModel`, `DashboardViewModel`, `DeviceManagerViewModel`, `LogsViewModel`, `SettingsViewModel`, `AboutViewModel`, `BrandWorkspaceViewModel`, `ProtocolWorkspaceViewModel`, `ConfigurationViewModel`, `DriversViewModel`.

2. **`KDBMobileTool.Infrastructure`** (`net8.0`)
   - **Execution**: `AsyncProcessRunner` (`ProcessStartInfo.ArgumentList`, concurrent stdout/stderr draining, timeout & cancellation tree-kill).
   - **USB**: `WindowsUsbDeviceDetector` using `System.Management` (`Win32_PnPEntity` queries and `__InstanceCreationEvent` / `__InstanceDeletionEvent` watchers).
   - **Logging**: `FileAppLogger` writing structured daily log files to `%LOCALAPPDATA%\KDBMobileTool\Logs` and maintaining an in-memory buffer.
   - **Configuration & Protocol Boundaries**: `JsonSettingsService` (atomic JSON persistence at `%LOCALAPPDATA%\KDBMobileTool\settings.json`), `StubAdbService`, `StubFastbootService`.

3. **`KDBMobileTool.App`** (`net8.0-windows`, WPF)
   - Composition root (`App.xaml.cs`) configuring `Microsoft.Extensions.DependencyInjection` and global exception logging.
   - `WpfDispatcherService` marshaling background events onto the WPF UI thread.
   - `MainWindow` and modular Views (`DashboardView`, `DeviceManagerView`, `LogsView`, `SettingsView`, `AboutView`).

4. **`KDBMobileTool.Tests`** (`net8.0`)
   - xUnit test suite testing ViewModels, navigation, USB event synchronization, error handling, and logging using deterministic fakes.
