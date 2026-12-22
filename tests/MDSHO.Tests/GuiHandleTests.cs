using System;
using System.Runtime.InteropServices;
using Xunit;

namespace MDSHO.Tests {

  /// <summary>
  /// Windows gives a process at most 10,000 GDI and 10,000 USER handles; past that, showing a window throws. Tests that
  /// leave windows open (or leak brushes, icons, bitmaps) grow the counts until a late test in the one-process run
  /// crashes. A whole run stays far below these limits (peaks of about 400 GDI and 80 USER handles).
  /// </summary>
  public class GuiHandleTests {
    private const int GdiObjects = 0, UserObjects = 1, GdiObjectsPeak = 2, UserObjectsPeak = 4;

    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, int flags);

    private static int Count(int flags) => GetGuiResources(new IntPtr(-1), flags); // -1: this process

    [Fact]
    public void The_test_process_never_holds_many_GDI_or_USER_handles() {
      Assert.True(Count(GdiObjects) < 1000, "GDI handles open now: " + Count(GdiObjects));
      Assert.True(Count(UserObjects) < 1000, "USER handles open now: " + Count(UserObjects));
      Assert.True(Count(GdiObjectsPeak) < 2000, "Most GDI handles open at once so far: " + Count(GdiObjectsPeak));
      Assert.True(Count(UserObjectsPeak) < 2000, "Most USER handles open at once so far: " + Count(UserObjectsPeak));
    }
  }
}
