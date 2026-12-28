using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;

namespace TranslationPortal.Directions;

internal static class OnnxCpuRuntime
{
    private static readonly byte[] LibraryHash =
        Convert.FromHexString("b95efb2113b603bbbf3f191061c5516a871ed546893c820e4f3b7b6c358dbf2a");
    private const string ResolverSet = "TranslationPortal.OnnxCpuRuntime";
    private static readonly object LoadGate = new();
    private static bool loaded;

    public static SessionOptions CreateSessionOptions()
    {
        LoadOnce();
        SuppressTelemetry();
        return new()
        {
            IntraOpNumThreads = 1,
            InterOpNumThreads = 1,
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL,
        };
    }

    // A later Windows tracing subscription can re-enable the provider between native operations.
    public static void SuppressTelemetry() => OrtEnv.Instance().DisableTelemetryEvents();

    private static void LoadOnce()
    {
        lock (LoadGate)
        {
            if (loaded)
            {
                return;
            }

            // Load before the binding initializes so a temporary access failure can be retried.
            var assembly = typeof(InferenceSession).Assembly;
            var handle = LoadPinnedBinary(assembly);
            try
            {
                DisablePlatformTelemetry(handle);
                // The binding keeps native delegates for the life of the process, and takes one resolver in it. The app and
                // the engine host each compile this file in; where a check runs both in one process, the first has set it.
                if (AppContext.GetData(ResolverSet) is null)
                {
                    NativeLibrary.SetDllImportResolver(assembly, (name, _, _) =>
                        name is "onnxruntime" or "onnxruntime.dll" ? handle : IntPtr.Zero);
                    AppContext.SetData(ResolverSet, true);
                }

                loaded = true;
            }
            catch
            {
                NativeLibrary.Free(handle);
                throw;
            }
        }
    }

    private static IntPtr LoadPinnedBinary(Assembly assembly)
    {
        // Windows 11 can have an older system ONNX Runtime. Version skew can crash the managed binding's initializer.
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "onnxruntime.dll"));
        if (!SHA256.HashData(file).AsSpan().SequenceEqual(LibraryHash))
        {
            throw new InvalidDataException("The ONNX Runtime library does not match the shipped version.");
        }

        return NativeLibrary.Load(file.Name, assembly, DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
    }

    private static void DisablePlatformTelemetry(IntPtr library)
    {
        // The native runtime can log when OrtEnv is first created. In the pinned DLL, DisableTelemetryEvents
        // uses the Windows platform provider directly and does not read its OrtEnv argument.
        // Both slots are part of version 1 of OrtApi in onnxruntime_c_api.h.
        const int disableTelemetrySlot = 6;
        const int releaseStatusSlot = 93;
        var getApiBase = Marshal.GetDelegateForFunctionPointer<GetOrtApiBase>(
            NativeLibrary.GetExport(library, "OrtGetApiBase"));
        var getApi = Marshal.GetDelegateForFunctionPointer<GetOrtApi>(Marshal.ReadIntPtr(getApiBase()));
        var api = getApi(1);
        var disable = Marshal.GetDelegateForFunctionPointer<DisableTelemetryEvents>(
            Marshal.ReadIntPtr(api, disableTelemetrySlot * IntPtr.Size));
        var status = disable(IntPtr.Zero);
        if (status != IntPtr.Zero)
        {
            var release = Marshal.GetDelegateForFunctionPointer<ReleaseOrtStatus>(
                Marshal.ReadIntPtr(api, releaseStatusSlot * IntPtr.Size));
            release(status);
            throw new InvalidDataException("ONNX Runtime telemetry could not be disabled.");
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GetOrtApiBase();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GetOrtApi(uint version);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr DisableTelemetryEvents(IntPtr environment);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void ReleaseOrtStatus(IntPtr status);
}
