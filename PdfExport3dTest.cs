using System;
using System.IO;
using System.Text;
using ODA.Kernel.TD_RootIntegrated;
using ODA.Drawings.TD_DbCoreIntegrated;

namespace OdaSdk_First_NET_App
{
  /// <summary>
  /// Headless test for 3D PDF export. Creates an in-memory database with a 3D box
  /// (no DWG file required) and exports via PdfExport3dService.
  /// </summary>
  public static class PdfExport3dTest
  {
    public static string Run(OdDbHostAppServices hostApp, string outputPath = null)
    {
      if (outputPath == null)
        outputPath = Path.Combine(Path.GetTempPath(), "test_3d_export.pdf");

      var log = new StringBuilder();
      log.AppendLine($"Output: {outputPath}");
      log.AppendLine();

      try
      {
        log.AppendLine("[1] Creating in-memory database with 3D box...");
        OdDbDatabase db = CreateTestDatabase(hostApp);
        log.AppendLine("    OK");

        log.AppendLine("[2] Calling PdfExport3dService.Export (asMesh)...");
        PdfExport3dService.Export(db, hostApp, outputPath, asBRep: false);
        log.AppendLine("    OK");

        long size = new FileInfo(outputPath).Length;
        log.AppendLine($"[3] Output file size: {size:N0} bytes");
        log.AppendLine();
        log.AppendLine("SUCCESS");
      }
      catch (Exception ex)
      {
        log.AppendLine();
        log.AppendLine("FAILED");
        var e = ex;
        int depth = 0;
        while (e != null)
        {
          if (depth > 0) log.AppendLine($"--- Inner [{depth}] ---");
          log.AppendLine($"Type:    {e.GetType().FullName}");
          log.AppendLine($"Message: {e.Message}");
          log.AppendLine($"Stack:{Environment.NewLine}{e.StackTrace}");
          e = e.InnerException;
          depth++;
        }
      }

      return log.ToString();
    }

    private static OdDbDatabase CreateTestDatabase(OdDbHostAppServices hostApp)
    {
      OdDbDatabase db = hostApp.createDatabase();

      OdDb3dSolid solid = OdDb3dSolid.createObject();
      solid.setDatabaseDefaults(db);
      solid.createBox(10, 10, 10);

      OdCmColor red = new OdCmColor();
      red.setRGB(255, 0, 0);
      solid.setColor(red);

      OdGeMatrix3d mx = new OdGeMatrix3d();
      mx.setToRotation(0.785398, OdGeVector3d.kXAxis()); // 45 deg
      solid.transformBy(mx);
      mx.setToRotation(0.785398, OdGeVector3d.kYAxis());
      solid.transformBy(mx);

      OdDbBlockTableRecord modelSpace = db.getModelSpaceId().safeOpenObject(OdDb_OpenMode.kForWrite) as OdDbBlockTableRecord;
      modelSpace.appendOdDbEntity(solid);

      return db;
    }
  }
}
