using System.Runtime.CompilerServices;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;

/// <summary>
/// Initializes the test environment.
/// </summary>
internal static class TestInitializer {
  /// <summary>
  /// Sets up the test environment.
  /// </summary>
  [ModuleInitializer]
  public static void SetupEnvironment() {
    // Disable real driver IO to prevent terminal.gui from opening a real terminal.
    Environment.SetEnvironmentVariable("DisableRealDriverIO", "1");
    // Configure static Terminal.Gui test settings once so parallel UI tests do not race on them
    // or busy-spin at ushort.MaxValue iterations/sec (0 ms sleep).
    Application.MaximumIterationsPerSecond = 500;
    Driver.Force16Colors = false;
  }
}