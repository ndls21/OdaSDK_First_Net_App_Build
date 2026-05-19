using System;
using ODA.Kernel.TD_RootIntegrated;
using ODA.Kernel.TD_PdfExport;
using ODA.Drawings.TD_DbCoreIntegrated;

namespace OdaSdk_First_NET_App
{
  /// <summary>
  /// Shared 3D PDF export logic. Bypasses OdExPdfExportParamsFiller which has a broken
  /// PRC context creation path (missing OdRxObject.cast wrap). Follows the correct pattern
  /// from OdPdfExportWithPrcExample.cs in the ODA PRC SDK examples.
  /// </summary>
  public static class PdfExport3dService
  {
    public static void Export(OdDbDatabase db, OdDbHostAppServices hostApp, string outputPath, bool asBRep = false)
    {
      MemoryTransaction mTr = MemoryManager.GetMemoryManager().StartTransaction();
      try
      {
        // Step 1: load TD_PdfExport
        OdRxModule mod = TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("TD_PdfExport");
        if (mod == null) throw new Exception("Failed to load TD_PdfExport");

        // Step 2: load PRC modules in correct order
        if (null == TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("OdPrcModule", false))
          throw new Exception("Failed to load OdPrcModule");

        if (null == TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("OdDwg2PrcExport", false))
          throw new Exception("Failed to load OdDwg2PrcExport");

        if (null == TD_RootIntegrated_Globals.odrxDynamicLinker().loadModule("OdPrc2PdfModule", false))
          throw new Exception("Failed to load OdPrc2PdfModule");

        // Step 3: create exporter via module handle (not via loadApp return directly)
        TD_PDF_2D_EXPORT_PdfExportModule pdfModule = new TD_PDF_2D_EXPORT_PdfExportModule(OdRxModule.getCPtr(mod).Handle, false);
        TD_PDF_2D_EXPORT_OdPdfExport exporter = pdfModule.create();

        using (TD_PDF_2D_EXPORT_PDFExportParams pars = new TD_PDF_2D_EXPORT_PDFExportParams())
        {
          pars.setDatabase(db);
          pars.setVersion(OdPDF_PDFFormatVersions.kPDFv1_6);

          // Step 4: create output file stream
          OdStreamBuf outStream = TD_RootIntegrated_Globals.odrxSystemServices().createFile(
            outputPath,
            Oda_FileAccessMode.kFileWrite,
            Oda_FileShareMode.kShareDenyNo,
            Oda_FileCreationDisposition.kCreateAlways);
          pars.setOutput(outStream);

          pars.setExportFlags(
            TD_PDF_2D_EXPORT_PDFExport2DParams_PDFExportFlags.kDefault |
            TD_PDF_2D_EXPORT_PDFExport2DParams_PDFExportFlags.kZoomToExtentsMode);
          pars.setPRCMode(asBRep
            ? TD_PDF_2D_EXPORT_PRCExportParams_PRCSupport.kAsBrep
            : TD_PDF_2D_EXPORT_PRCExportParams_PRCSupport.kAsMesh);

          // Step 5: create PRC context using the correct pattern.
          // The broken filler calls:  result.setPRCContext(pCls.create())
          // The correct pattern is:   OdRxObject.cast(pClass.create())
          // The missing OdRxObject.cast() wrap is what causes NullReferenceException.
          OdRxClass pClass = OdRxClass.cast(
            TD_RootIntegrated_Globals.odrxClassDictionary().getAt("OdPrcContextForPdfExport_AllInSingleView"));
          if (pClass == null)
            throw new Exception("OdPrcContextForPdfExport_AllInSingleView not registered. Is OdPrc2PdfModule loaded?");

          OdRxObject pContext = OdRxObject.cast(pClass.create());
          if (pContext == null)
            throw new Exception("Failed to instantiate OdPrcContextForPdfExport_AllInSingleView");

          pars.setPRCContext(pContext);

          // Step 6: set active layout
          OdDbBlockTableRecord layoutBlock = db.getActiveLayoutBTRId().safeOpenObject() as OdDbBlockTableRecord;
          OdDbLayout layout = layoutBlock.getLayoutId().safeOpenObject() as OdDbLayout;
          pars.layouts().Add(layout.getLayoutName());
          pars.pageParams().resize(1);

          // Step 7: export
          uint errCode = exporter.exportPdf(pars);
          if (errCode != 0)
          {
            string errMsg = exporter.exportPdfErrorCode(errCode);
            throw new Exception($"PDF Export Error 0x{errCode:X}: {errMsg}");
          }
        }
      }
      finally
      {
        MemoryManager.GetMemoryManager().StopTransaction(mTr);
      }
    }
  }
}
