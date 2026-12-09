# Xbox Wireless Headset Tray Monitor

Resource-optimised Windows x64 tray application. Green = matching active Windows playback endpoint; red = disconnected or status unavailable. Original tray options, device-name filter, and automatic Windows startup retained.

## Changes

- Native Windows Core Audio `IMMNotificationClient` notifications replace continuous 1-second polling. Device state, addition, removal, render default-device and friendly-name changes trigger a refresh.
- 250 ms event coalescing avoids repeated enumeration during bursts of notifications. The callback posts work to the UI thread and does not query audio devices itself.
- One reusable COM enumerator. Normal checks inspect active render endpoints only, stop at first match and release device collections, devices, property stores and PROPVARIANT allocations deterministically.
- Custom multi-resolution headset application icon embedded in the EXE; original grey/green/red circular tray icons generated once and cached for the lifetime of the app.
- Configurable fallback check (default 60 seconds). If notification registration or a top-level audio query fails, retry every 5 seconds until recovery.
- Single-instance protection per Windows session. Existing HKCU Run registration preserved; registry write skipped if unchanged.
- NAudio removed. No third-party NuGet dependencies. No forced garbage collection, background busy loops or audio streaming.

## Build and run

Requires Windows 10/11 x64 and .NET 10 SDK. Framework-dependent executable requires the .NET 10 Desktop Runtime x64 on the target PC.

1. Exit the existing tray application before replacing it. Check Task Manager for duplicate processes and stop them if necessary.
2. Extract the complete updated project to a folder. Keep a backup of your existing `settings.json`.
3. Run `build.bat`, or run:

   ```powershell
   dotnet publish .\XboxHeadsetTray.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\publish
   ```

4. Publishing automatically copies the included `settings.json` beside `XboxHeadsetTray.exe`, including single-file publishing. Back up customised settings before publishing into an existing folder and restore them afterwards if needed. Run `publish\XboxHeadsetTray.exe`. Startup registration follows the path of the running executable.

For a self-contained alternative (larger deployment, no installed desktop runtime required):

```powershell
dotnet publish .\XboxHeadsetTray.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\publish-standalone
```

[![Architecture diagram of itish-vs/xbox-wireless-headset-tray-monitor](https://gitdiagram.com/itish-vs/xbox-wireless-headset-tray-monitor/diagram.png)](https://gitdiagram.com/itish-vs/xbox-wireless-headset-tray-monitor?utm_source=readme&utm_medium=picture)

## Configuration

Default `settings.json` is included in the project and copied to build and publish outputs. It stays external to the single-file executable so you can edit it. If deleted, the application recreates it on launch. Existing settings without the new field continue to work; the default is applied automatically. To adjust fallback checks, edit the file and restart the application:

```json
{
  "DeviceNameContains": "Xbox Headphones",
  "FallbackCheckSeconds": 60
}
```

`FallbackCheckSeconds` is clamped to 5–3600 seconds. Set it to 10 if the headset driver misses notifications and faster recovery is important. When notification registration fails, the recovery check remains 5 seconds regardless of this setting.

Right-click the tray icon to manually check status, list all playback devices, edit settings or exit. Double-click to check status immediately.

## Verification on Windows

- Launch with headset powered off. Confirm red icon; power on and confirm green, then power off and confirm red. Repeat multiple times.
- Unplug/reconnect wireless adapter. Test Windows sleep/resume. If driver misses notifications, fallback checks should detect the reported endpoint state.
- Open Show playback devices and compare reported state against tray status. Confirm Check now and Open settings file work.
- Launch a second copy; only one tray instance should remain. Exit via tray menu; confirm process disappears. Restart Windows and verify startup.
- Compare old/new process CPU and memory in Task Manager or Process Explorer under same conditions. Observe idle for 10–15 minutes and after repeated connections. CPU Time is more useful than a single CPU percentage; compare Private Bytes/private working set over time.
- With a healthy notification subscription, default periodic checks fall from 86,400 to 1,440 per 24 hours (98.33% fewer scheduled checks; excludes events/manual checks). This is not a measured CPU or RAM reduction. .NET and WinForms retain baseline memory.

## Limitations

Detection remains based on the Windows playback endpoint `Active` state, not Bluetooth radio or headset telemetry. If the adapter/driver reports an active endpoint while the headset is off, neither the original nor this implementation can reliably identify physical disconnection. Missed events can delay detection by up to the configured fallback interval under normal scheduling.

Source reviewed against Windows MMDevice API interface definitions. Windows build, actual hardware behaviour and performance have not been tested in the Linux editing environment; complete the verification steps above before replacing your working installation permanently.

References: https://learn.microsoft.com/en-us/windows/win32/coreaudio/device-events and https://learn.microsoft.com/en-us/windows/win32/coreaudio/device-properties.
