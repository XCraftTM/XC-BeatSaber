#nullable enable
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace XC.Core.Networking
{
    /// <summary>
    /// One-time process-wide initialization of native ENet, including loading
    /// <c>enet.dll</c> from Beat Saber's <c>Libs/</c> folder on Windows/Mono.
    /// </summary>
    /// <remarks>
    /// Game-independent on purpose (compiled into XC.Core, XC.FakeClient and XC.Server.Tests).
    /// </remarks>
    internal static class EnetRuntime
    {
        private static readonly object Gate = new object();
        private static bool _initialized;

        /// <summary>Ensures native ENet is loaded and initialized for this process.</summary>
        public static void EnsureInitialized(IXcNetworkLog? log = null)
        {
            if (_initialized)
            {
                return;
            }

            lock (Gate)
            {
                if (_initialized)
                {
                    return;
                }

                TryPreloadWindowsNativeLibrary(log);
                if (!ENet.Library.Initialize())
                {
                    throw new InvalidOperationException("Failed to initialize native ENet library.");
                }

                _initialized = true;
            }
        }

        private const string WindowsLibraryFileName =
#if XC_NATIVE_ENET_NAME
            "xc_enet.dll";
#else
            "enet.dll";
#endif

        private static void TryPreloadWindowsNativeLibrary(IXcNetworkLog? log)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return;
            }

            // BSIPA loads plugins from memory (Assembly.Location can be empty) and Unity's
            // BaseDirectory points at Beat Saber_Data/Managed. Probe Libs/Native/ (BSIPA's
            // native DLL folder) and Libs/ across all plausible roots, set the DLL search dir,
            // and preload with LoadLibrary so Mono's P/Invoke resolves our DLL cleanly without
            // colliding with Beat Saber's own Beat Saber_Data/Plugins/x86_64/enet.dll.
            string location = Assembly.GetExecutingAssembly().Location;
            string? assemblyDir = string.IsNullOrEmpty(location) ? null : Path.GetDirectoryName(location);
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string curDir = Environment.CurrentDirectory;

            string[] candidates =
            {
                assemblyDir != null ? Path.Combine(assemblyDir, WindowsLibraryFileName) : string.Empty,
                assemblyDir != null ? Path.GetFullPath(Path.Combine(assemblyDir, "..", "Libs", "Native", WindowsLibraryFileName)) : string.Empty,
                assemblyDir != null ? Path.GetFullPath(Path.Combine(assemblyDir, "..", "Libs", WindowsLibraryFileName)) : string.Empty,
                Path.Combine(curDir, "Libs", "Native", WindowsLibraryFileName),
                Path.Combine(curDir, "Libs", WindowsLibraryFileName),
                Path.Combine(baseDir, "Libs", "Native", WindowsLibraryFileName),
                Path.Combine(baseDir, "Libs", WindowsLibraryFileName),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "Libs", "Native", WindowsLibraryFileName)),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "Libs", WindowsLibraryFileName)),
            };

            foreach (string path in candidates)
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    continue;
                }

                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    SetDllDirectory(dir!);
                }

                IntPtr handle = LoadLibrary(path);
                if (handle != IntPtr.Zero)
                {
                    log?.Info($"Preloaded native ENet from '{path}' (handle=0x{handle.ToInt64():X}).");
                    return;
                }

                log?.Warn($"LoadLibrary('{path}') failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            log?.Warn($"Could not find native {WindowsLibraryFileName} (curDir='{curDir}', baseDir='{baseDir}').");
        }

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool SetDllDirectory(string lpPathName);
    }
}
