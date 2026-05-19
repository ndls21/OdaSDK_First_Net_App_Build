using System;
using System.IO;
using System.Runtime.InteropServices;
using ODA.Kernel.TD_RootIntegrated;
using ODA.Drawings.TD_DbCoreIntegrated;

namespace OdaSdk_First_NET_App
{
  class TestSystemServices : RxSystemServicesImpl
  {
    public TestSystemServices()
    {
      TD_RootIntegrated_Globals.odActivate(ActivationData.userInfo, ActivationData.userSignature);
    }
  }

  class TestHostAppServices : ExHostAppServices { }

  static class Program
  {
    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    static int Main(string[] args)
    {
      string outputPath = args.Length > 1
        ? args[1]
        : Path.Combine(Path.GetTempPath(), "test_3d_export.pdf");

      string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "--mesh";

      uint exitCode = 2;
      try
      {
        var sysServices = new TestSystemServices();
        var hostApp = new TestHostAppServices();
        TD_DbCoreIntegrated_Globals.odInitialize(sysServices);

        string result;
        if (mode == "--textured-cube")
        {
          result = PdfExport3dTexturedCubeTest.Run(outputPath);
        }
        else
        {
          result = PdfExport3dTest.Run(hostApp, outputPath);
        }

        Console.WriteLine(result);
        exitCode = result.Contains("SUCCESS") ? 0u : 1u;
      }
      catch (Exception ex)
      {
        Console.WriteLine($"FATAL: {ex.GetType().Name}: {ex.Message}");
        Console.WriteLine(ex.StackTrace);
        exitCode = 2;
      }

      // TerminateProcess bypasses DLL_PROCESS_DETACH — avoids native ODA crash on exit.
      Console.Out.Flush();
      TerminateProcess(GetCurrentProcess(), exitCode);
      return (int)exitCode;
    }
  }
}
