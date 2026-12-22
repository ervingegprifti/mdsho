using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MDSHO.Tests {

  /// <summary>
  /// A Windows desktop of this test process's own, never shown, for the threads that make windows, when the environment
  /// variable MDSHO_TESTS_OWN_DESKTOP is 1 (tools/test.ps1 sets it). A desktop has its own active window, keyboard focus
  /// and mouse capture, so the test windows never take them from the user, another app or another test process, and
  /// several test processes can run at once. Tests marked [Trait("Category", "Desktop")] need the real desktop (a context
  /// menu doesn't take the keyboard on a desktop that is never shown); without the variable every test uses it.
  /// </summary>
  internal static class TestDesktop {
    private const uint GenericAll = 0x10000000;
    private const uint ApartmentThreaded = 0x2;
    private static readonly object gate = new object();
    // The thread starts stay alive while their threads run.
    private static readonly List<ThreadStart> starts = new List<ThreadStart>();
    private static IntPtr desktop;

    /// <summary>Whether this process puts its window threads on a desktop of its own.</summary>
    public static bool Enabled { get; } = Environment.GetEnvironmentVariable("MDSHO_TESTS_OWN_DESKTOP") == "1";

    /// <summary>The name of the desktop, unique to this process.</summary>
    public static string Name { get; } = "MDSHO.Tests." + Environment.ProcessId;

    /// <summary>
    /// Starts a background STA thread, on the test desktop when <see cref="Enabled"/>, that runs <paramref name="body"/>,
    /// which must catch its own exceptions. A thread can only move to another desktop before it is a window thread, and a
    /// managed STA thread already is one when it starts (COM made it so), so on the test desktop this is a plain Windows
    /// thread that moves first and then becomes STA. When the move fails, this throws and the body never runs.
    /// </summary>
    public static void StartStaThread(Action body) {
      if (!Enabled) {
        System.Threading.Thread managed = new System.Threading.Thread(() => body()) { IsBackground = true };
        managed.SetApartmentState(System.Threading.ApartmentState.STA);
        managed.Start();
        return;
      }
      Exception setupFailure = null;
      using (System.Threading.ManualResetEventSlim setUp = new System.Threading.ManualResetEventSlim()) {
        ThreadStart start = null;
        lock (gate) {
          if (desktop == IntPtr.Zero) {
            desktop = CreateDesktop(Name, IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
            if (desktop == IntPtr.Zero) {
              throw new Win32Exception(Marshal.GetLastWin32Error(), "The test desktop could not be made");
            }
          }
          start = parameter => {
            try {
              if (!SetThreadDesktop(desktop)) {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "A test thread could not move to the test desktop");
              }
              int result = CoInitializeEx(IntPtr.Zero, ApartmentThreaded);
              if (result < 0) {
                throw new COMException("A test thread could not become STA", result);
              }
            } catch (Exception ex) {
              setupFailure = ex;
            }
            bool ok = setupFailure == null;
            setUp.Set();
            if (ok) {
              body();
            }
            lock (gate) {
              starts.Remove(start);
            }
            return 0;
          };
          starts.Add(start);
        }
        IntPtr thread = CreateThread(IntPtr.Zero, UIntPtr.Zero, Marshal.GetFunctionPointerForDelegate(start), IntPtr.Zero, 0, out _);
        if (thread == IntPtr.Zero) {
          throw new Win32Exception(Marshal.GetLastWin32Error(), "The test desktop thread could not be made");
        }
        CloseHandle(thread);
        setUp.Wait();
      }
      if (setupFailure != null) {
        throw new InvalidOperationException("The test desktop thread could not start: " + setupFailure.Message, setupFailure);
      }
    }

    private delegate uint ThreadStart(IntPtr parameter);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr deviceMode, uint flags, uint access, IntPtr attributes);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetThreadDesktop(IntPtr desktop);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint init);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateThread(IntPtr attributes, UIntPtr stackSize, IntPtr start, IntPtr parameter, uint flags, out uint id);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
  }
}
