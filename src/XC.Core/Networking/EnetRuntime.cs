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
        public static void EnsureInitialized()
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

                TryPreloadWindowsNativeLibrary();
                if (!ENet.Library.Initialize())
                {
                    throw new InvalidOperationException("Failed to initialize native ENet library.");
                }

                _initialized = true;
            }
        }

        private static void TryPreloadWindowsNativeLibrary()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return;
            }

            // BSIPA places managed dependencies and enet.dll into <BeatSaberDir>/Libs/.
            // Preloading it into the process lets Mono's [DllImport("enet")] find it immediately.
            string? assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string[] candidates =
            {
                assemblyDir != null ? Path.Combine(assemblyDir, "enet.dll") : string.Empty,
                assemblyDir != null ? Path.GetFullPath(Path.Combine(assemblyDir, "..", "Libs", "enet.dll")) : string.Empty,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Libs", "enet.dll"),
            };

            foreach (string path in candidates)
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    LoadLibrary(path);
                    return;
                }
            }
        }

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);
    }
}
