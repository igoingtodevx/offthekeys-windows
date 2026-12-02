using System;
using System.Runtime.InteropServices;

namespace Voica;

/// <summary>
/// Official Windows builds of ONNX Runtime collect telemetry through ETW (provider "Microsoft.ML.ONNXRuntime",
/// events such as ProcessInfo / SessionCreation / RuntimeError) and leave it on unless told otherwise
/// (onnxruntime.ai: "only official Windows ORT builds have telemetry collection capabilities"). The runtime
/// that sherpa-onnx ships carries the same provider. Offthekeys promises no telemetry, so it switches it
/// off once at startup, process-wide, through ORT's own C API before the VAD runs.
/// </summary>
public static class OrtTelemetry
{
    [DllImport("onnxruntime", CallingConvention = CallingConvention.Winapi)]
    private static extern IntPtr OrtGetApiBase();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr GetApiFn(uint version);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr CreateEnvFn(int logSeverityLevel, [MarshalAs(UnmanagedType.LPStr)] string logId, out IntPtr env);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr EnvFn(IntPtr env);

    // OrtApi (version 1, ABI-stable): 0 CreateStatus, 1 GetErrorCode, 2 GetErrorMessage, 3 CreateEnv,
    // 4 CreateEnvWithCustomLogger, 5 EnableTelemetryEvents, 6 DisableTelemetryEvents.
    private const int CreateEnvIndex = 3;
    private const int DisableTelemetryIndex = 6;
    private const int OrtLoggingLevelError = 3;

    private static IntPtr _env;   // kept for the life of the process; ORT's env is a shared singleton

    /// <summary>Turns ORT telemetry off for the whole process. True on success; never throws.</summary>
    public static bool DisableProcessWide()
    {
        try
        {
            var apiBase = OrtGetApiBase();
            if (apiBase == IntPtr.Zero) return false;
            var getApi = Marshal.GetDelegateForFunctionPointer<GetApiFn>(Marshal.ReadIntPtr(apiBase, 0));
            var api = getApi(1);
            if (api == IntPtr.Zero) return false;

            if (_env == IntPtr.Zero)
            {
                var createEnv = Marshal.GetDelegateForFunctionPointer<CreateEnvFn>(Marshal.ReadIntPtr(api, CreateEnvIndex * IntPtr.Size));
                if (createEnv(OrtLoggingLevelError, "Offthekeys", out _env) != IntPtr.Zero || _env == IntPtr.Zero) return false;
            }

            var disable = Marshal.GetDelegateForFunctionPointer<EnvFn>(Marshal.ReadIntPtr(api, DisableTelemetryIndex * IntPtr.Size));
            return disable(_env) == IntPtr.Zero;
        }
        catch (Exception ex)
        {
            Log.Error("could not switch off ONNX Runtime telemetry", ex);
            return false;
        }
    }
}
