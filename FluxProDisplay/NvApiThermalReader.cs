using System.Globalization;
using System.Runtime.InteropServices;

namespace FluxProDisplay;

internal sealed class NvApiThermalReader
{
    private const string GpuIdentifierPrefix = "/gpu-nvidia/";
    private const int MaxGpus = 64;
    private const int SensorDataLength = 42;
    private const int SensorDataVersion = (SensorDataLength * sizeof(int)) | (2 << 16);
    private const int CoreTemperatureIndex = 10; // Version, mask, and eight reserved words precede temperatures.

    private readonly EnumPhysicalGpus? _enumPhysicalGpus;
    private readonly GetThermalSensors? _getThermalSensors;
    private readonly IntPtr[] _gpuHandles = new IntPtr[MaxGpus];
    private readonly int[] _sensorData = new int[SensorDataLength];

    public NvApiThermalReader()
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8) return;

        try
        {
            var path = Path.Combine(Environment.SystemDirectory, "nvapi64.dll");
            if (!NativeLibrary.TryLoad(path, out var library)) return;
            if (!NativeLibrary.TryGetExport(library, "nvapi_QueryInterface", out var export)) return;

            var queryInterface = Marshal.GetDelegateForFunctionPointer<QueryInterface>(export);
            var initialize = GetFunction<Initialize>(queryInterface, 0x0150E828);
            if (initialize == null || initialize() != 0) return;

            _enumPhysicalGpus = GetFunction<EnumPhysicalGpus>(queryInterface, 0xE5AC921F);
            _getThermalSensors = GetFunction<GetThermalSensors>(queryInterface, 0x65FE3AAD);
        }
        catch (Exception exception) when (exception is ArgumentException or
                                           BadImageFormatException or
                                           DllNotFoundException or
                                           EntryPointNotFoundException)
        {
            System.Diagnostics.Trace.TraceError("NVAPI thermal initialization failed: {0}", exception);
        }
    }

    public float? ReadCoreTemperature(string hardwareIdentifier)
    {
        if (_enumPhysicalGpus == null || _getThermalSensors == null)
            return null;

        if (!hardwareIdentifier.StartsWith(GpuIdentifierPrefix, StringComparison.Ordinal) ||
            !int.TryParse(
                hardwareIdentifier.AsSpan(GpuIdentifierPrefix.Length),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var gpuIndex))
        {
            return null;
        }

        if (_enumPhysicalGpus(_gpuHandles, out var gpuCount) != 0 ||
            gpuIndex >= Math.Min(gpuCount, MaxGpus))
        {
            return null;
        }

        Array.Clear(_sensorData);
        _sensorData[0] = SensorDataVersion;
        _sensorData[1] = 1;
        if (_getThermalSensors(_gpuHandles[gpuIndex], _sensorData) != 0)
            return null;

        var rawTemperature = _sensorData[CoreTemperatureIndex];
        return rawTemperature > 0 ? rawTemperature / 256f : null;
    }

    private static T? GetFunction<T>(QueryInterface queryInterface, uint id) where T : Delegate
    {
        var pointer = queryInterface(id);
        return pointer == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(pointer);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Initialize();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EnumPhysicalGpus([Out] IntPtr[] handles, out int count);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetThermalSensors(IntPtr gpu, [In, Out] int[] data);
}
