using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ODA.Drawings.TD_DbCoreIntegrated;
using ODA.Kernel.TD_RootIntegrated;
using OdDrawingsExamplesMgdLib.Export.Pdf;
using OdKernelExamplesMgdLib.Export.Pdf;

namespace OdaSdk_First_NET_App
{
  public partial class Form1
  {
    private bool _pdfExportUiInitialized;
    private Button _openDwgButton;
    private Button _exportPdfButton;
    private string _currentDwgPath;
    private OdDbDatabase _currentDatabase;

    protected override void OnShown(EventArgs e)
    {
      base.OnShown(e);

      if (_pdfExportUiInitialized)
        return;

      _pdfExportUiInitialized = true;

      EnsureCommandBarLayout();
    }

    private void EnsureCommandBarLayout()
    {
      HideBuiltInOpenButton();

      _openDwgButton = new Button
      {
        Text = "Open DWG/DXF",
        AutoSize = true
      };
      _openDwgButton.Click += OpenDwgButton_Click;

      _exportPdfButton = new Button
      {
        Text = "Export PDF",
        AutoSize = true,
        Enabled = false
      };
      _exportPdfButton.Click += ExportButton_Click;

      var hostPanel = new FlowLayoutPanel
      {
        Dock = DockStyle.Top,
        AutoSize = true,
        Padding = new Padding(6),
        WrapContents = false
      };
      hostPanel.Controls.Add(_openDwgButton);
      hostPanel.Controls.Add(_exportPdfButton);
      Controls.Add(hostPanel);
      hostPanel.BringToFront();
    }

    private void HideBuiltInOpenButton()
    {
      var builtIn = Controls
        .OfType<Control>()
        .SelectMany(EnumerateDescendantsAndSelf)
        .OfType<Button>()
        .FirstOrDefault(button => string.Equals(button.Text, "Open Dwg File", StringComparison.OrdinalIgnoreCase));
      if (builtIn == null)
        return;

      builtIn.Visible = false;
      builtIn.Enabled = false;
    }

    private static System.Collections.Generic.IEnumerable<Control> EnumerateDescendantsAndSelf(Control root)
    {
      if (root == null)
        yield break;

      yield return root;
      foreach (Control child in root.Controls)
      {
        foreach (var descendant in EnumerateDescendantsAndSelf(child))
          yield return descendant;
      }
    }

    private void ExportButton_Click(object sender, EventArgs e)
    {
      if (hostAppServices == null)
      {
        MessageBox.Show("ODA host services are not initialized.", "Export PDF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return;
      }

      if (_currentDatabase == null)
      {
        MessageBox.Show("Load a DWG first.", "Export PDF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return;
      }

      using (var saveFileDialog = new SaveFileDialog())
      {
        saveFileDialog.Filter = "PDF files (*.pdf)|*.pdf";
        saveFileDialog.FileName = string.IsNullOrWhiteSpace(_currentDwgPath)
          ? "output.pdf"
          : Path.GetFileNameWithoutExtension(_currentDwgPath) + ".pdf";

        if (saveFileDialog.ShowDialog() != DialogResult.OK)
          return;

        try
        {
          TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("TD_PdfExport", false);

          var filler = new OdExDwgToPdfExportParamsFiller
          {
            PdfFilePath = saveFileDialog.FileName,
            HatchDPI = 150,
            GeomDPI = 300,
            ZoomToExtents = true
          };

          using (var exportParams = filler.Generate(_currentDatabase, hostAppServices))
          {
            var exporter = new OdExPdfExport();
            exporter.Export(exportParams);
          }

          MessageBox.Show("PDF export completed.", "Export PDF", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
          MessageBox.Show(exception.Message, "Export PDF Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
      }
    }

    private void OpenDwgButton_Click(object sender, EventArgs e)
    {
      if (hostAppServices == null)
      {
        MessageBox.Show("ODA host services are not initialized.", "Open DWG", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return;
      }

      using (var openFileDialog = new OpenFileDialog())
      {
        openFileDialog.Filter = "DWG files (*.dwg)|*.dwg|DXF files (*.dxf)|*.dxf|All files (*.*)|*.*";
        if (openFileDialog.ShowDialog() != DialogResult.OK)
          return;

        try
        {
          StartTransactionForDatabase();
          _currentDwgPath = openFileDialog.FileName;
          _currentDatabase = hostAppServices.readFile(_currentDwgPath);
          renderingPanel.SetDatabase(_currentDatabase);
          _exportPdfButton.Enabled = _currentDatabase != null;
        }
        catch (Exception exception)
        {
          _currentDwgPath = null;
          _currentDatabase = null;
          _exportPdfButton.Enabled = false;
          MessageBox.Show(exception.Message, "Open DWG Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
      }
    }
  }
}
