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
    private Button _export3dPdfButton;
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

      _export3dPdfButton = new Button
      {
        Text = "Export 3D PDF",
        AutoSize = true,
        Enabled = false
      };
      _export3dPdfButton.Click += Export3dPdfButton_Click;

      var hostPanel = new FlowLayoutPanel
      {
        Dock = DockStyle.Top,
        AutoSize = true,
        Padding = new Padding(6),
        WrapContents = false
      };

      hostPanel.Controls.Add(_openDwgButton);
      hostPanel.Controls.Add(_exportPdfButton);
      hostPanel.Controls.Add(_export3dPdfButton);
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
      ExportPdfCore(use3d: false);
    }

    private void Export3dPdfButton_Click(object sender, EventArgs e)
    {
      ExportPdfCore(use3d: true);
    }

    private void ExportPdfCore(bool use3d)
    {
      string title = use3d ? "Export 3D PDF" : "Export PDF";

      if (hostAppServices == null)
      {
        MessageBox.Show("ODA host services are not initialized.", title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return;
      }

      if (_currentDatabase == null)
      {
        MessageBox.Show("Load a DWG first.", title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

        string finalPath = saveFileDialog.FileName;
        string tempPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".pdf");

        try
        {
          TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("TD_PdfExport", false);

          if (use3d)
          {
            // Use shared service which follows the correct SDK pattern
            PdfExport3dService.Export(_currentDatabase, hostAppServices, tempPath, asBRep: false);
          }
          else
          {
            TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("TD_PdfExport", false);
            var filler = new OdExDwgToPdfExportParamsFiller
            {
              PdfFilePath = tempPath,
              HatchDPI = 150,
              GeomDPI = 300,
              ZoomToExtents = true
            };
            using (var exportParams = filler.Generate(_currentDatabase, hostAppServices))
            {
              var exporter = new OdExPdfExport();
              exporter.Export(exportParams);
            }
          }

          // Release native file handles before copying
          GC.Collect();
          GC.WaitForPendingFinalizers();

          File.Copy(tempPath, finalPath, overwrite: true);

          MessageBox.Show($"{title} completed.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
          var sb = new System.Text.StringBuilder();
          var ex = exception;
          int depth = 0;
          while (ex != null)
          {
            if (depth > 0) sb.AppendLine().AppendLine($"--- Inner Exception (level {depth}) ---");
            sb.AppendLine($"Type: {ex.GetType().FullName}");
            sb.AppendLine($"Message: {ex.Message}");
            sb.AppendLine($"StackTrace:{Environment.NewLine}{ex.StackTrace}");
            ex = ex.InnerException;
            depth++;
          }

          using (var form = new Form
          {
            Text = $"{title} Failed",
            Width = 800,
            Height = 500,
            StartPosition = FormStartPosition.CenterParent
          })
          {
            var textBox = new TextBox
            {
              Multiline = true,
              ScrollBars = ScrollBars.Both,
              Dock = DockStyle.Fill,
              ReadOnly = true,
              Font = new System.Drawing.Font("Consolas", 9f),
              Text = sb.ToString()
            };
            form.Controls.Add(textBox);
            form.ShowDialog(this);
          }
        }
        finally
        {
          try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort cleanup */ }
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
          renderingPanel.Invalidate();
          _exportPdfButton.Enabled = _currentDatabase != null;
          _export3dPdfButton.Enabled = _currentDatabase != null;
        }
        catch (Exception exception)
        {
          _currentDwgPath = null;
          _currentDatabase = null;
          _exportPdfButton.Enabled = false;
          _export3dPdfButton.Enabled = false;
          MessageBox.Show(exception.Message, "Open DWG Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
      }
    }
  }
}
