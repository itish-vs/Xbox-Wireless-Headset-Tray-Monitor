using System.Runtime.InteropServices;
using static XboxHeadsetTray.CoreAudioInterop;

namespace XboxHeadsetTray;

internal sealed record PlaybackDeviceInfo(string Name, string State);

// Owned by the tray/UI thread. The COM callback only requests a refresh.
internal sealed class HeadsetMonitor : IDisposable
{
    private readonly EndpointNotificationClient _notificationClient;
    private IMMDeviceEnumerator? _enumerator;
    private bool _registered;

    public HeadsetMonitor(Action changed) => _notificationClient = new(changed);
    public bool NotificationsAvailable => _registered;

    private IMMDeviceEnumerator GetEnumerator()
    {
        if (_enumerator is null)
        {
            var type = Type.GetTypeFromCLSID(EnumeratorClsid, throwOnError: true)!;
            _enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(type)!;
        }
        if (!_registered)
        {
            try
            {
                Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_notificationClient));
                _registered = true;
            }
            catch (COMException) { /* Retry at the next fallback check. */ }
        }
        return _enumerator;
    }

    public bool IsHeadsetConnected(string nameContains)
    {
        IMMDeviceCollection? devices = null;
        try
        {
            Marshal.ThrowExceptionForHR(GetEnumerator().EnumAudioEndpoints(Render, Active, out devices));
            Marshal.ThrowExceptionForHR(devices.GetCount(out uint count));
            for (uint i = 0; i < count; i++)
            {
                IMMDevice? device = null;
                try
                {
                    Marshal.ThrowExceptionForHR(devices.Item(i, out device));
                    if (ReadName(device).Contains(nameContains, StringComparison.OrdinalIgnoreCase))
                    {
                        // Recheck state in case it changed since enumeration.
                        Marshal.ThrowExceptionForHR(device.GetState(out uint state));
                        if ((state & Active) != 0)
                            return true;
                    }
                }
                catch (COMException) { /* Endpoint may disappear during enumeration. */ }
                finally { Release(device); }
            }
            return false;
        }
        finally { Release(devices); }
    }

    public List<PlaybackDeviceInfo> GetPlaybackDevices()
    {
        var result = new List<PlaybackDeviceInfo>();
        IMMDeviceCollection? devices = null;
        try
        {
            Marshal.ThrowExceptionForHR(GetEnumerator().EnumAudioEndpoints(Render, AllStates, out devices));
            Marshal.ThrowExceptionForHR(devices.GetCount(out uint count));
            for (uint i = 0; i < count; i++)
            {
                IMMDevice? device = null;
                try
                {
                    Marshal.ThrowExceptionForHR(devices.Item(i, out device));
                    string name;
                    string state;
                    try { name = ReadName(device); }
                    catch (COMException ex) { name = $"(Name unavailable: {ex.Message})"; }
                    try
                    {
                        Marshal.ThrowExceptionForHR(device.GetState(out uint value));
                        state = value switch
                        {
                            1 => "Active", 2 => "Disabled", 4 => "NotPresent", 8 => "Unplugged",
                            _ => $"Unknown ({value})"
                        };
                    }
                    catch (COMException ex) { state = $"Unknown ({ex.Message})"; }
                    result.Add(new(name, state));
                }
                catch (COMException) { /* Endpoint disappeared. */ }
                finally { Release(device); }
            }
            return result;
        }
        finally { Release(devices); }
    }

    private static string ReadName(IMMDevice device)
    {
        IPropertyStore? store = null;
        PropVariant value = default;
        try
        {
            Marshal.ThrowExceptionForHR(device.OpenPropertyStore(0, out store)); // STGM_READ
            var key = FriendlyName;
            Marshal.ThrowExceptionForHR(store.GetValue(ref key, out value));
            return value.Type == 31 // VT_LPWSTR
                ? Marshal.PtrToStringUni(value.Pointer) ?? "Unknown"
                : "Unknown";
        }
        finally
        {
            PropVariantClear(ref value);
            Release(store);
        }
    }

    // Reset after an audio-service failure; next check recreates the COM object.
    public void Reset()
    {
        if (_enumerator is null) return;
        try
        {
            if (_registered)
                _enumerator.UnregisterEndpointNotificationCallback(_notificationClient);
        }
        catch (COMException) { }
        finally
        {
            _registered = false;
            Release(_enumerator);
            _enumerator = null;
        }
    }

    public void Dispose() => Reset();
}
