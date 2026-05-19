using System.IO;

namespace OdaSdk_First_NET_App
{
  /// <summary>
  /// Test: exports a Minecraft-style textured cube to a 3D PDF via PrcMeshPdfExporter.
  /// To test a different mesh, call PrcMeshPdfExporter.ExportToPdf(yourMesh, path) directly.
  /// </summary>
  public static class PdfExport3dTexturedCubeTest
  {
    public static string Run(string outputPath = null)
    {
      if (outputPath == null)
        outputPath = Path.Combine(Path.GetTempPath(), "textured_cube.pdf");

      PrcTexturedMesh cube = PrcTexturedMesh.CreateMinecraftCube();
      return PrcMeshPdfExporter.ExportToPdf(cube, outputPath);
    }
  }
}
