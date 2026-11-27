using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace ZtpLab04.Infrastructure.Interop;

/// <summary>
/// Low-level P/Invoke bindings to the compiled native ecCodes C library (libeccodes.dll on Windows, libeccodes.so on Linux).
/// Uses CLong, CULong, and nuint for binary ABI compatibility across Windows LLP64 and Linux LP64 platforms.
/// </summary>
public static class EcCodesNative
{
    private const string LibraryName = "eccodes";
    private static readonly object InitLock = new();
    private static bool _isInitialized;
    private static string _loadedLibraryPath = string.Empty;
    private static string _definitionsPath = string.Empty;
    private static string _samplesPath = string.Empty;

    public const double MissingDouble = -1e100;

    static EcCodesNative()
    {
        EnsureInitialized();
    }

    public static string LoadedLibraryPath
    {
        get
        {
            EnsureInitialized();
            return _loadedLibraryPath;
        }
    }

    public static string DefinitionsPath
    {
        get
        {
            EnsureInitialized();
            return _definitionsPath;
        }
    }

    public static string SamplesPath
    {
        get
        {
            EnsureInitialized();
            return _samplesPath;
        }
    }

    /// <summary>
    /// Ensures the native ecCodes dynamic library and definition tables are resolved and initialized.
    /// </summary>
    public static void EnsureInitialized()
    {
        if (_isInitialized)
        {
            return;
        }

        lock (InitLock)
        {
            if (_isInitialized)
            {
                return;
            }

            string nativeRoot = LocateNativeRootDirectory();
            ConfigurePathsAndPreloadDependencies(nativeRoot);

            NativeLibrary.SetDllImportResolver(typeof(EcCodesNative).Assembly, ResolveDllImport);

            if (!string.IsNullOrWhiteSpace(_definitionsPath) && Directory.Exists(_definitionsPath))
            {
                codes_context_set_definitions_path(IntPtr.Zero, _definitionsPath);
            }

            if (!string.IsNullOrWhiteSpace(_samplesPath) && Directory.Exists(_samplesPath))
            {
                codes_context_set_samples_path(IntPtr.Zero, _samplesPath);
            }

            // Enable multi-field GRIB2 message support (required for NOAA GFS/GEFS combined U/V wind messages)
            codes_grib_multi_support_on(IntPtr.Zero);

            _isInitialized = true;
        }
    }

    /// <summary>
    /// Returns the human-readable ecCodes semantic version string (e.g., "2.38.3") from the native integer version code.
    /// </summary>
    public static (string FormattedVersion, int RawVersion) GetVersion()
    {
        EnsureInitialized();
        int raw = (int)codes_get_api_version().Value;
        int major = raw / 10000;
        int minor = (raw % 10000) / 100;
        int patch = raw % 100;
        return ($"{major}.{minor}.{patch}", raw);
    }

    /// <summary>
    /// Converts a native ecCodes error code into its human-readable error message.
    /// </summary>
    public static string GetErrorMessage(int errorCode)
    {
        if (errorCode == 0)
        {
            return "No error";
        }

        IntPtr ptr = codes_get_error_message(errorCode);
        return ptr == IntPtr.Zero ? $"Unknown ecCodes error ({errorCode})" : (Marshal.PtrToStringUTF8(ptr) ?? $"Error {errorCode}");
    }

    /// <summary>
    /// Reads a UTF-8 string value for a GRIB key from an active ecCodes handle.
    /// </summary>
    public static bool TryGetString(IntPtr handle, string key, out string value)
    {
        byte[] buffer = new byte[512];
        nuint length = (nuint)buffer.Length;

        int err = codes_get_string(handle, key, buffer, ref length);
        if (err != 0 || length == 0)
        {
            value = string.Empty;
            return false;
        }

        int actualLen = (int)Math.Min(length, (nuint)buffer.Length);
        int nullIdx = Array.IndexOf(buffer, (byte)0, 0, actualLen);
        if (nullIdx >= 0)
        {
            actualLen = nullIdx;
        }

        value = Encoding.UTF8.GetString(buffer, 0, actualLen).Trim();
        return true;
    }

    /// <summary>
    /// Reads a 64-bit integer value for a GRIB key from an active ecCodes handle.
    /// </summary>
    public static bool TryGetLong(IntPtr handle, string key, out long value)
    {
        int err = codes_get_long(handle, key, out CLong cVal);
        if (err != 0)
        {
            value = 0;
            return false;
        }

        value = cVal.Value;
        return true;
    }

    /// <summary>
    /// Reads a double-precision floating-point value for a GRIB key from an active ecCodes handle.
    /// </summary>
    public static bool TryGetDouble(IntPtr handle, string key, out double value)
    {
        int err = codes_get_double(handle, key, out value);
        return err == 0;
    }

    private static IntPtr ResolveDllImport(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, LibraryName, StringComparison.OrdinalIgnoreCase))
        {
            return IntPtr.Zero;
        }

        if (!string.IsNullOrWhiteSpace(_loadedLibraryPath) && File.Exists(_loadedLibraryPath))
        {
            return NativeLibrary.Load(_loadedLibraryPath);
        }

        return NativeLibrary.Load(libraryName, assembly, searchPath);
    }

    private static void ConfigurePathsAndPreloadDependencies(string nativeRoot)
    {
        string winDefPath = Path.Combine(nativeRoot, "win-x64", "share", "eccodes", "definitions");
        string linuxDefPath = Path.Combine(nativeRoot, "linux-x64", "share", "eccodes", "definitions");

        if (Directory.Exists(winDefPath))
        {
            _definitionsPath = winDefPath.Replace('\\', '/');
            _samplesPath = Path.Combine(nativeRoot, "win-x64", "share", "eccodes", "samples").Replace('\\', '/');
        }
        else if (Directory.Exists(linuxDefPath))
        {
            _definitionsPath = linuxDefPath.Replace('\\', '/');
            _samplesPath = Path.Combine(nativeRoot, "linux-x64", "share", "eccodes", "samples").Replace('\\', '/');
        }

        if (!string.IsNullOrWhiteSpace(_definitionsPath))
        {
            Environment.SetEnvironmentVariable("ECCODES_DEFINITION_PATH", _definitionsPath);
        }

        if (!string.IsNullOrWhiteSpace(_samplesPath))
        {
            Environment.SetEnvironmentVariable("ECCODES_SAMPLES_PATH", _samplesPath);
        }

        if (OperatingSystem.IsWindows())
        {
            string winBinDir = Path.Combine(nativeRoot, "win-x64", "bin");
            string candidateDll = Path.Combine(winBinDir, "libeccodes.dll");
            if (!File.Exists(candidateDll))
            {
                candidateDll = Path.Combine(winBinDir, "eccodes.dll");
            }

            if (Directory.Exists(winBinDir))
            {
                string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                if (!currentPath.Contains(winBinDir, StringComparison.OrdinalIgnoreCase))
                {
                    Environment.SetEnvironmentVariable("PATH", $"{winBinDir};{currentPath}");
                }

                foreach (string dep in new[] { "libwinpthread-1.dll", "libgcc_s_seh-1.dll", "libstdc++-6.dll", "libaec.dll" })
                {
                    string depPath = Path.Combine(winBinDir, dep);
                    if (File.Exists(depPath))
                    {
                        NativeLibrary.TryLoad(depPath, out _);
                    }
                }
            }

            if (File.Exists(candidateDll))
            {
                _loadedLibraryPath = candidateDll;
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            string linuxLibDir = Path.Combine(nativeRoot, "linux-x64", "lib");
            string candidateSo = Path.Combine(linuxLibDir, "libeccodes.so");

            if (Directory.Exists(linuxLibDir))
            {
                foreach (string aecCandidate in Directory.GetFiles(linuxLibDir, "libaec.so*"))
                {
                    NativeLibrary.TryLoad(aecCandidate, out _);
                }
            }

            if (File.Exists(candidateSo))
            {
                _loadedLibraryPath = candidateSo;
            }
        }
    }

    private static string LocateNativeRootDirectory()
    {
        string? envDir = Environment.GetEnvironmentVariable("ECCODES_NATIVE_DIR");
        if (!string.IsNullOrWhiteSpace(envDir) && Directory.Exists(envDir))
        {
            return Path.GetFullPath(envDir);
        }

        foreach (string startDir in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            DirectoryInfo? current = new(startDir);
            while (current is not null)
            {
                string candidate = Path.Combine(current.FullName, "native");
                if (Directory.Exists(candidate) &&
                    (Directory.Exists(Path.Combine(candidate, "win-x64")) ||
                     Directory.Exists(Path.Combine(candidate, "linux-x64"))))
                {
                    return candidate;
                }

                current = current.Parent;
            }
        }

        return Path.Combine(Directory.GetCurrentDirectory(), "native");
    }

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern CLong codes_get_api_version();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr codes_get_error_message(int code);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void codes_context_set_definitions_path(
        IntPtr c,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void codes_context_set_samples_path(
        IntPtr c,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void codes_grib_multi_support_on(IntPtr c);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr codes_grib_handle_new_from_multi_message(
        IntPtr c,
        ref IntPtr data,
        ref nuint dataLen,
        out int error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr codes_handle_new_from_message(
        IntPtr c,
        IntPtr data,
        nuint dataLen);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_get_message(
        IntPtr h,
        out IntPtr message,
        out nuint messageLength);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_handle_delete(IntPtr h);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_get_long(
        IntPtr h,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        out CLong value);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_get_double(
        IntPtr h,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        out double value);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_get_string(
        IntPtr h,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        [Out] byte[] value,
        ref nuint length);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_get_size(
        IntPtr h,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        out nuint size);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_get_double_array(
        IntPtr h,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        [Out] double[] vals,
        ref nuint length);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_grib_get_data(
        IntPtr h,
        [Out] double[] lats,
        [Out] double[] lons,
        [Out] double[] values);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr codes_grib_nearest_new(
        IntPtr h,
        out int error);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_grib_nearest_find(
        IntPtr nearest,
        IntPtr h,
        double inlat,
        double inlon,
        CULong flags,
        [Out] double[] outlats,
        [Out] double[] outlons,
        [Out] double[] values,
        [Out] double[] distances,
        [Out] int[] indexes,
        ref nuint len);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int codes_grib_nearest_delete(IntPtr nearest);
}
