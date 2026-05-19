using System;
using System.IO;
using ODA.Kernel.TD_RootIntegrated;
using ODA.Prc.OdPrcModule;
using ODA.Prc.OdPrc2PdfModule;
using ODA.Publish.PdfPublish;

namespace OdaSdk_First_NET_App
{
  /// <summary>
  /// Converts any <see cref="PrcTexturedMesh"/> to a 3D PDF via:
  ///   mesh → OdPrcFile (built in-memory) → OdMemoryStream → PdfPublish → .pdf
  ///
  /// Required ODA modules: OdPrcModule, PdfPublish (loaded on first call).
  /// </summary>
  public static class PrcMeshPdfExporter
  {
    public static string ExportToPdf(PrcTexturedMesh mesh, string outputPath)
    {
      var log = new System.Text.StringBuilder();
      log.AppendLine($"Output: {outputPath}");
      log.AppendLine($"Mesh  : {mesh.VertexCount} vertices, {mesh.TriangleCount} triangles");
      log.AppendLine($"Texture: {mesh.TextureWidth}x{mesh.TextureHeight} RGB");

      try
      {
        // [1] Modules
        log.AppendLine("[1] Loading modules...");
        if (TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("OdPrcModule", false) == null)
          throw new Exception("Failed to load OdPrcModule");
        if (TD_RootIntegrated_Globals.odrxDynamicLinker().loadApp("PdfPublish", false) == null)
          throw new Exception("Failed to load PdfPublish");
        log.AppendLine("    OK");

        // [2] PRC file skeleton
        log.AppendLine("[2] Building PRC file...");
        OdPrcFile pFile        = CreateFileModel();
        OdPrcFileStructure fst = pFile.fileStructures()[pFile.fileStructures().Count - 1];
        log.AppendLine("    OK");

        // [3] Inline texture → OdPrcPicture
        log.AppendLine("[3] Embedding texture...");
        OdPrcPicture picture = EmbedTexture(fst, mesh);
        log.AppendLine("    OK");

        // [4] Material → TextureDefinition → TextureApplication → LineStyle
        log.AppendLine("[4] Creating material...");
        OdPrcObjectId styleId = CreateTexturedMaterial(fst, picture);
        log.AppendLine("    OK");

        // [5] Scene graph: ProductOccurrence → PartDefinition → PolyBrepModel
        log.AppendLine("[5] Building scene graph...");
        OdPrcProductOccurrence rootPO = fst
          .fileStructureTree().internalData()
          .getRootProductOccurrenceID()
          .openObject(OpenMode.kForWrite) as OdPrcProductOccurrence;
        OdPrcPartDefinition pd = CreatePartDefinition(fst, rootPO);
        OdPrcPolyBrepModel polyBrep = OdPrcPolyBrepModel.createObject();
        fst.addObject(polyBrep);
        pd.representationItem().Add(polyBrep.objectId());
        polyBrep.setstyleId(styleId);
        polyBrep.setBehaviourBitField(OdPrcModule_Globals.PRC_GRAPHICS_Show);
        log.AppendLine("    OK");

        // [6] Tessellation from mesh data
        log.AppendLine("[6] Building tessellation...");
        BuildTessellation(fst, polyBrep, mesh);
        log.AppendLine("    OK");

        // [7] PRC → memory stream
        log.AppendLine("[7] Serialising PRC...");
        OdStreamBuf prcStream = OdMemoryStream.createNew();
        pFile.writeFile(prcStream);
        prcStream.rewind();
        log.AppendLine($"    PRC size: {prcStream.length():N0} bytes");

        // [8] Bounds from vertex data (OdPrcExtentsCalculator is unreliable on
        //     freshly built in-memory files, so we compute directly).
        log.AppendLine("[8] Computing bounds...");
        var (minX, minY, minZ, maxX, maxY, maxZ) = mesh.ComputeBounds();
        log.AppendLine($"    min=({minX:F3},{minY:F3},{minZ:F3}) max=({maxX:F3},{maxY:F3},{maxZ:F3})");

        // [9] PDF document
        log.AppendLine("[9] Building PDF...");
        string pdfPath = BuildPdf(prcStream, minX, minY, minZ, maxX, maxY, maxZ, outputPath);
        log.AppendLine("    OK");

        long size = new FileInfo(pdfPath).Length;
        log.AppendLine($"[10] File size: {size:N0} bytes");
        log.AppendLine();
        log.AppendLine("SUCCESS");
        log.AppendLine("Open in Adobe Acrobat to view the 3D model.");
      }
      catch (Exception ex)
      {
        log.AppendLine($"FAILED: {ex.GetType().Name}: {ex.Message}");
        log.AppendLine(ex.StackTrace);
      }

      return log.ToString();
    }

    // -----------------------------------------------------------------------
    // PRC topology helpers
    // -----------------------------------------------------------------------

    private static OdPrcFile CreateFileModel()
    {
      OdPrcFile pFile = OdPrcFile.createObject();
      pFile.setVersions(8137, 8137);
      pFile.setfileStructureId(OdPrcUniqueId.generateUID());
      pFile.modelFileData().unit().setUnitFromCADFile(true);
      pFile.modelFileData().unit().setUnit(1); // 1 mm

      OdPrcFileStructure fst = OdPrcFileStructure.createObject();
      pFile.fileStructures().Add(fst);
      fst.setfileStructureId(OdPrcUniqueId.generateUID());
      pFile.addFileStructure(ref fst);

      OdPrcFileStructureGlobals g = fst.fileStructureGlobals();
      g.setTessellationChordHeightRatio(2000);
      g.setTessellationAngleDegree(40);
      fst.setVersions(8137, 8137);

      OdPrcProductOccurrence rootPO = OdPrcProductOccurrence.createObject();
      fst.addObject(rootPO);
      fst.fileStructureTree().internalData().setRootProductOccurrence(rootPO.objectId());
      pFile.modelFileData().addStartRootOccurrence(rootPO);

      return pFile;
    }

    private static OdPrcPartDefinition CreatePartDefinition(OdPrcFileStructure fst, OdPrcProductOccurrence po)
    {
      OdPrcPartDefinition pd = OdPrcPartDefinition.createObject();
      fst.addObject(pd);
      fst.fileStructureTree().partDefinition().Add(pd.objectId());
      po.referencesOfProductOccurrence().setCorrespondingPartDefinition(pd.objectId());
      return pd;
    }

    // -----------------------------------------------------------------------
    // Texture
    // -----------------------------------------------------------------------

    private static OdPrcPicture EmbedTexture(OdPrcFileStructure fst, PrcTexturedMesh mesh)
    {
      OdBinaryData pixels = new OdBinaryData();
      foreach (byte b in mesh.TextureRGB)
        pixels.Add(b);

      OdPrcUncompressedFiles unFile = new OdPrcUncompressedFiles();
      unFile.fileContents().Add(pixels);
      fst.setuncompressedFiles(unFile);

      OdPrcPicture picture = OdPrcPicture.createObject();
      picture.setFormat(2);                          // 2 = RGB
      picture.setPixelWidth((uint)mesh.TextureWidth);
      picture.setPixelHeight((uint)mesh.TextureHeight);
      picture.setUncompressedFileIndex(0);
      fst.fileStructureGlobals().pictures().Add(picture);

      return picture;
    }

    private static OdPrcObjectId CreateTexturedMaterial(OdPrcFileStructure fst, OdPrcPicture picture)
    {
      OdPrcRgbColorArray colors = fst.fileStructureGlobals().colors();
      colors.Add(new OdPrcRgbColor(1, 1, 1));  // index 0: white  (ambient/diffuse/specular)
      colors.Add(new OdPrcRgbColor(0, 0, 0));  // index 1: black  (emissive)

      OdPrcMaterialGeneric mat = OdPrcMaterialGeneric.createObject();
      fst.addObject(mat);
      mat.setAmbient(new OdPrcColorIndex(0));
      mat.setDiffuse(new OdPrcColorIndex(0));
      mat.setEmissive(new OdPrcColorIndex(1));
      mat.setSpecular(new OdPrcColorIndex(0));
      mat.setShininess(0.5f);
      mat.setAmbientAlpha(1); mat.setDiffuseAlpha(1);
      mat.setEmissiveAlpha(1); mat.setSpecularAlpha(1);
      fst.fileStructureGlobals().materials().Add(mat.objectId());

      OdPrcTextureDefinition texDef = OdPrcTextureDefinition.createObject();
      fst.addObject(texDef);
      texDef.setpicture(picture);
      texDef.setTextureDimension(2);
      texDef.textureMappingType().seteMappingType(EPRCTextureMappingType.KEPRCTextureMappingType_Stored);
      texDef.setTextureMappingAttributes(OdPrcModule_Globals.PRC_TEXTURE_MAPPING_DIFFUSE);
      texDef.textureMappingAttributesIntensities().Add(1.0f);
      texDef.textureMappingAttributesComponents().Add((char)OdPrcModule_Globals.PRC_TEXTURE_MAPPING_COMPONENTS_RGB);
      texDef.setTextureFunction((uint)EPRCTextureFunction.KEPRCTextureFunction_Modulate);
      texDef.setBlendSrcRgb((uint)EPRCTextureBlendParameter.KEPRCTextureBlendParameter_Unknown);
      texDef.setBlendSrcAlpha((uint)EPRCTextureBlendParameter.KEPRCTextureBlendParameter_Unknown);
      texDef.setTextureApplyingMode(OdPrcModule_Globals.PRC_TEXTURE_APPLYING_MODE_NONE);
      texDef.setTextureWrappingModeS((uint)EPRCTextureWrappingMode.KEPRCTextureWrappingMode_Repeat);
      texDef.setTextureWrappingModeT((uint)EPRCTextureWrappingMode.KEPRCTextureWrappingMode_Repeat);
      texDef.removeTextureTransformation();
      fst.fileStructureGlobals().textureDefinitions().Add(texDef.objectId());

      OdPrcTextureApplication texApp = OdPrcTextureApplication.createObject();
      fst.addObject(texApp);
      texApp.setTextureDefinitionID(texDef.objectId());
      texApp.setMaterialGenericID(mat.objectId());

      return OdPrcCategory1LineStyle.createByMaterial(texApp.objectId(), ref fst);
    }

    // -----------------------------------------------------------------------
    // Tessellation
    //
    // PRC triangulatedIndex layout for PRC_FACETESSDATA_TriangleTextured:
    //   per vertex: [normalFloatIdx, uvFloatIdx, posFloatIdx]
    //
    // Since we use per-vertex normals/UVs with the same index as positions,
    // for vertex i: normalIdx = i*3, uvIdx = i*2, coordIdx = i*3
    // -----------------------------------------------------------------------

    private static void BuildTessellation(
      OdPrcFileStructure fst, OdPrcPolyBrepModel polyBrep, PrcTexturedMesh mesh)
    {
      OdPrc3dTess tess = OdPrc3dTess.createObject();
      tess.setIsCalculated(true);
      tess.setHasFaces(true);
      tess.setHasLoops(false);
      tess.setMustRecalculateNormals(false);
      fst.fileStructureTessellation().tessellations().Add(tess);
      polyBrep.settessellation(tess);

      // ---- positions ----
      OdFloatArray coords = tess.coordinates();
      foreach (float f in mesh.Positions)
        coords.Add(f);

      // ---- per-vertex normals (computed from mesh) ----
      OdFloatArray normals = tess.normalCoordinate();
      foreach (float f in mesh.ComputeNormals())
        normals.Add(f);

      // ---- UVs ----
      OdFloatArray uvs = tess.textureCoordinate();
      foreach (float f in mesh.UVs)
        uvs.Add(f);

      // ---- index array: for each triangle, 3 × [normalIdx, uvIdx, coordIdx] ----
      OdUInt32Array indices = tess.triangulatedIndex();
      int t = mesh.TriangleCount;
      for (int i = 0; i < t; i++)
      {
        int i0 = mesh.Triangles[i * 3];
        int i1 = mesh.Triangles[i * 3 + 1];
        int i2 = mesh.Triangles[i * 3 + 2];
        indices.Add((uint)(i0 * 3)); indices.Add((uint)(i0 * 2)); indices.Add((uint)(i0 * 3));
        indices.Add((uint)(i1 * 3)); indices.Add((uint)(i1 * 2)); indices.Add((uint)(i1 * 3));
        indices.Add((uint)(i2 * 3)); indices.Add((uint)(i2 * 2)); indices.Add((uint)(i2 * 3));
      }

      // ---- single face entry covering all triangles ----
      OdPrcTessFace face = new OdPrcTessFace();
      face.setStartTriangulated(0);
      face.setUsedEntitiesFlag(OdPrcModule_Globals.PRC_FACETESSDATA_TriangleTextured);
      face.setNumberOfTextureCoordinateIndexes(1);
      face.setBehaviour(1);
      face.sizesTriangulated().Add((uint)t);
      tess.faceTessellation().Add(face);
    }

    // -----------------------------------------------------------------------
    // PDF assembly via PdfPublish
    // -----------------------------------------------------------------------

    private static string BuildPdf(
      OdStreamBuf prcStream,
      double minX, double minY, double minZ,
      double maxX, double maxY, double maxZ,
      string outputPath)
    {
      // --- camera derived from bounding box ---
      double cx    = (minX + maxX) / 2;
      double cy    = (minY + maxY) / 2;
      double cz    = (minZ + maxZ) / 2;
      double sz    = Math.Max(Math.Max(maxX - minX, maxY - minY), maxZ - minZ);
      if (sz < 1e-6) sz = 1.0;  // degenerate mesh guard
      double dist  = sz * 3.0;
      const double iso = 0.57735; // 1/√3

      OdPrcHostAppServices prcHost = new OdPrcHostAppServices();

      OdPdfPublish_OdFile     publisher = OdPdfPublish_OdFile.createObject();
      OdPdfPublish_OdDocument doc       = OdPdfPublish_OdDocument.createObject();
      doc.setHostServices(prcHost);
      doc.setInformation(
        "3D Mesh", "ODA .NET SDK",
        "PrcMeshPdfExporter output", "ODA .NET SDK",
        "PRC,PDF,3D", "ODA PDF Publish");

      OdPdfPublish_OdPage page = OdPdfPublish_OdPage.createObject();
      page.setOrientation(OdPdfPublish_Page_Orientation.kLandscape);
      doc.addPage(page);

      // 3D annotation — full page (A4 landscape = 842 × 595 pt)
      OdPdfPublish_OdCADModel  model = OdPdfPublish_OdCADModel.createObject();
      model.setSource(prcStream);
      OdPdfPublish_OdAnnotation annot = OdPdfPublish_OdAnnotation.createObject();
      annot.setSource(model);
      annot.setTransparentBackground(false);
      annot.setBorderWidth(0);
      annot.setName("3D Model");
      page.addAnnotation(annot, new OdGsDCRect(10, 832, 10, 585));

      // Default isometric camera pointing at the bounding-box centre
      OdPdfPublish_OdCamera cam = OdPdfPublish_OdCamera.createObject();
      cam.setPosition(new OdGePoint3d(cx + dist * iso, cy - dist * iso, cz + dist * iso));
      cam.setTarget(new OdGePoint3d(cx, cy, cz));
      cam.setUpVector(new OdGeVector3d(0, 0, 1));
      cam.setField(sz * 1.5, sz * 1.5);
      cam.setProjection(OdPdfPublish_Camera_Projection.kPerspective);

      OdPdfPublish_OdView view = OdPdfPublish_OdView.createObject();
      view.setCamera(cam);
      view.setExternalName("Default");
      view.setInternalName("Default");
      view.setDefault(true);
      view.setBackgroundColor(0x00FFFFFF);  // white
      view.setLighting(OdPdfPublish_Lighting_Mode.kDefault);
      view.setRendering(OdPdfPublish_Rendering_Mode.kDefault);

      OdPdfPublish_OdArtwork artwork = OdPdfPublish_OdArtwork.createObject();
      artwork.addView(view);
      annot.setArtwork(artwork);

      OdResult res = (OdResult)publisher.exportPdf(doc, outputPath);
      if (res != OdResult.eOk)
        throw new Exception($"exportPdf returned {res}");

      return outputPath;
    }
  }
}
