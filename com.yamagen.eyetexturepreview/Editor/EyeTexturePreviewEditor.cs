// Author: Yamagen
// Date: 2025-09-02
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public class EyeTexturePreviewEditor : EditorWindow
{
    // ... (member variables) ...
    private SkinnedMeshRenderer targetRenderer;
    private DefaultAsset textureFolder;
    private List<Texture2D> eyeTextures = new List<Texture2D>();
    private Vector2 scrollPosition;

    private Texture originalTexture;
    private float originalUseTexValue;
    private bool isPreviewing = false;

    private int selectedMaterialIndex = 0;
    private string[] materialNames = new string[0];

    private List<Texture2D> generatedPreviews = new List<Texture2D>();
    private bool isGenerating = false;
    private int selectedGridIndex = -1;
    private Texture2D selectedPreviewTexture;

    private float zoomLevel = 1.0f;
    private Vector2 panOffset = Vector2.zero;

    // Advanced Settings
    private bool advancedSettingsFoldout = false;
    private int selectedPropertyIndex = 1; // Default to _Main2ndTex
    private readonly string[] propertyDisplayNames = { "メインカラー (_MainTex)", "メインカラー2nd (_Main2ndTex)", "メインカラー3rd (_Main3rdTex)" };
    private readonly string[] propertyInternalNames = { "_MainTex", "_Main2ndTex", "_Main3rdTex" };
    private string TargetPropertyName => propertyInternalNames[selectedPropertyIndex];
    private string UseTargetPropertyName => "_Use" + TargetPropertyName.Substring(1); // e.g. _UseMain2ndTex

    [MenuItem("Yamagen/Eye Texture Preview")]
    public static void ShowWindow()
    {
        EyeTexturePreviewEditor window = GetWindow<EyeTexturePreviewEditor>("アイテクスチャ プレビュー");
        window.minSize = new Vector2(800, 600);
    }

    private void OnGUI()
    {
        GUILayout.Label("アイテクスチャ プレビューツール", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("1. RendererとTexture Folderをセットします.\n" +
                            "2. 「プレビューを生成」ボタンでプレビューを生成します.\n" +
                            "3. 生成されたプレビューをクリックするとSceneに適用、右に拡大表示されます。", MessageType.Info);

        EditorGUI.BeginChangeCheck();
        targetRenderer = (SkinnedMeshRenderer)EditorGUILayout.ObjectField("Target Renderer", targetRenderer, typeof(SkinnedMeshRenderer), true);
        if (EditorGUI.EndChangeCheck())
        {
            UpdateMaterialList();
        }

        if (materialNames.Length > 1)
        {
            selectedMaterialIndex = EditorGUILayout.Popup("Target Material", selectedMaterialIndex, materialNames);
        }

        EditorGUI.BeginChangeCheck();
        textureFolder = (DefaultAsset)EditorGUILayout.ObjectField("Texture Folder", textureFolder, typeof(DefaultAsset), false);
        if (EditorGUI.EndChangeCheck())
        {
            LoadTextures();
            ClearGeneratedPreviews();
        }

        // Advanced Settings Foldout
        advancedSettingsFoldout = EditorGUILayout.Foldout(advancedSettingsFoldout, "アドバンス設定");
        if (advancedSettingsFoldout)
        {
            EditorGUI.indentLevel++;
            int newPropertyIndex = EditorGUILayout.Popup("Target Property", selectedPropertyIndex, propertyDisplayNames);
            if (newPropertyIndex != selectedPropertyIndex)
            {
                // Revert current preview before changing the target property
                RevertTexture();
                selectedPropertyIndex = newPropertyIndex;
            }
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space();

        using (new EditorGUI.DisabledScope(targetRenderer == null || eyeTextures.Count == 0 || isGenerating))
        {
            if (GUILayout.Button(isGenerating ? "生成中..." : "プレビューを生成"))
            {
                GeneratePreviews();
            }
        }

        using (new EditorGUI.DisabledScope(selectedPreviewTexture == null))
        {
            if (GUILayout.Button("選択中のプレビューを保存..."))
            {
                SaveSelectedPreview();
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.BeginHorizontal();

        // Left Pane
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.Width(240));
        int gridWidth = 2;
        List<Texture2D> displayList = generatedPreviews.Count > 0 ? generatedPreviews : eyeTextures;
        int newSelection = GUILayout.SelectionGrid(selectedGridIndex, displayList.ToArray(), gridWidth, GetGridStyle());
        if (newSelection != selectedGridIndex)
        {
            selectedGridIndex = newSelection;
            if (generatedPreviews.Count > 0 && selectedGridIndex >= 0 && selectedGridIndex < generatedPreviews.Count)
            {
                selectedPreviewTexture = generatedPreviews[selectedGridIndex];
            }
            if(selectedGridIndex >= 0 && selectedGridIndex < eyeTextures.Count)
            {
                PreviewTexture(eyeTextures[selectedGridIndex]);
            }
        }
        EditorGUILayout.EndScrollView();

        // Right Pane
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        DrawMagnifiedView();
        EditorGUILayout.EndVertical();

        EditorGUILayout.EndHorizontal();
        EditorGUILayout.Space();

        // Bottom Controls
        using (new EditorGUI.DisabledScope(!isPreviewing))
        {
            if (GUILayout.Button("適用"))
            {
                ApplyTexture();
            }
            if (GUILayout.Button("元に戻す"))
            {
                RevertTexture();
            }
        }
    }

    private void UpdateMaterialList()
    {
        if (targetRenderer == null) { materialNames = new string[0]; } else { materialNames = targetRenderer.sharedMaterials.Select((mat, i) => $"{i}: {mat.name}").ToArray(); }
        selectedMaterialIndex = 0;
        ClearGeneratedPreviews();
    }

    private Material GetTargetMaterial()
    {
        if (targetRenderer == null || selectedMaterialIndex < 0 || selectedMaterialIndex >= targetRenderer.sharedMaterials.Length) { return null; }
        return targetRenderer.sharedMaterials[selectedMaterialIndex];
    }

    private void DrawMagnifiedView()
    {
        if (selectedPreviewTexture == null) { GUILayout.Label("左のリストからプレビューを選択", EditorStyles.centeredGreyMiniLabel); return; }
        Rect viewRect = EditorGUILayout.GetControlRect(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        GUI.BeginGroup(viewRect);
        float zoomedWidth = viewRect.width * zoomLevel;
        float zoomedHeight = viewRect.height * zoomLevel;
        float aspect = (float)selectedPreviewTexture.width / selectedPreviewTexture.height;
        if (zoomedWidth / aspect > zoomedHeight) { zoomedWidth = zoomedHeight * aspect; } else { zoomedHeight = zoomedWidth / aspect; }
        Rect textureRect = new Rect(panOffset.x + (viewRect.width - zoomedWidth) / 2, panOffset.y + (viewRect.height - zoomedHeight) / 2, zoomedWidth, zoomedHeight);
        GUI.DrawTexture(textureRect, selectedPreviewTexture, ScaleMode.ScaleToFit);
        GUI.EndGroup();
        if (viewRect.Contains(Event.current.mousePosition) && Event.current.type == EventType.MouseDrag) { panOffset += Event.current.delta; Repaint(); }
        EditorGUILayout.BeginHorizontal();
        zoomLevel = EditorGUILayout.Slider("ズーム", zoomLevel, 1.0f, 10.0f);
        if (GUILayout.Button("表示をリセット", GUILayout.Width(100))) { ResetZoomAndPan(); }
        EditorGUILayout.EndHorizontal();
    }

    private void ResetZoomAndPan() { zoomLevel = 1.0f; panOffset = Vector2.zero; Repaint(); }

    private void GeneratePreviews()
    {
        Material mat = GetTargetMaterial();
        if (mat == null) { EditorUtility.DisplayDialog("エラー", "対象のマテリアルが見つかりません。", "OK"); return; }

        isGenerating = true;
        ClearGeneratedPreviews();
        var sceneCam = SceneView.lastActiveSceneView.camera;
        if (sceneCam == null) { EditorUtility.DisplayDialog("エラー", "Sceneビューが見つかりません。", "OK"); isGenerating = false; return; }
        
        GameObject camGO = new GameObject("__PreviewCamera");
        camGO.hideFlags = HideFlags.HideAndDontSave;
        Camera cam = camGO.AddComponent<Camera>();
        cam.CopyFrom(sceneCam);
        cam.cameraType = CameraType.Preview;
        cam.forceIntoRenderTexture = true;
        cam.scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        RenderTexture rt = new RenderTexture(1024, 1024, 24);
        cam.targetTexture = rt;
        
        Texture originalTexForGeneration = mat.GetTexture(TargetPropertyName);
        float originalUseValue = 0f;
        bool hasUseProp = mat.HasProperty(UseTargetPropertyName);
        if(hasUseProp) { originalUseValue = mat.GetFloat(UseTargetPropertyName); mat.SetFloat(UseTargetPropertyName, 1f); }

        for (int i = 0; i < eyeTextures.Count; i++)
        {
            EditorUtility.DisplayProgressBar("プレビュー生成中", "処理中: " + eyeTextures[i].name + "...", (float)i / eyeTextures.Count);
            mat.SetTexture(TargetPropertyName, eyeTextures[i]);
            SceneView.RepaintAll();
            cam.Render();
            Texture2D screenshot = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            screenshot.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            screenshot.Apply();
            RenderTexture.active = null;
            generatedPreviews.Add(screenshot);
        }
        mat.SetTexture(TargetPropertyName, originalTexForGeneration);
        if(hasUseProp) { mat.SetFloat(UseTargetPropertyName, originalUseValue); }
        
        DestroyImmediate(camGO);
        rt.Release();
        DestroyImmediate(rt);
        EditorUtility.ClearProgressBar();
        isGenerating = false;
        Repaint();
    }

    private void SaveSelectedPreview()
    {
        string defaultName = eyeTextures[selectedGridIndex].name + ".png";
        string path = EditorUtility.SaveFilePanel("選択中のプレビューを保存", "", defaultName, "png");
        if (string.IsNullOrEmpty(path)) return;
        byte[] pngData = selectedPreviewTexture.EncodeToPNG();
        File.WriteAllBytes(path, pngData);
        EditorUtility.DisplayDialog("成功", "プレビューを保存しました: " + path, "OK");
    }

    private GUIStyle GetGridStyle() { /* ... unchanged ... */ GUIStyle style = new GUIStyle(GUI.skin.button); style.imagePosition = ImagePosition.ImageAbove; style.fixedWidth = 100; style.fixedHeight = 100; return style; }
    private void LoadTextures() { /* ... unchanged ... */ eyeTextures.Clear(); if (textureFolder == null) return; string folderPath = AssetDatabase.GetAssetPath(textureFolder); if (!Directory.Exists(folderPath)) return; string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folderPath }); foreach (string guid in guids) { string path = AssetDatabase.GUIDToAssetPath(guid); Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path); if (texture != null) eyeTextures.Add(texture); } }

    private void PreviewTexture(Texture2D newTexture)
    {
        Material mat = GetTargetMaterial();
        if (mat == null) return;

        if (!isPreviewing)
        {
            if (mat.HasProperty(TargetPropertyName))
            {
                originalTexture = mat.GetTexture(TargetPropertyName);
                if (mat.HasProperty(UseTargetPropertyName))
                {
                    originalUseTexValue = mat.GetFloat(UseTargetPropertyName);
                    mat.SetFloat(UseTargetPropertyName, 1f);
                }
                isPreviewing = true;
            }
            else
            {
                EditorUtility.DisplayDialog("エラー", $"選択中のマテリアルに{TargetPropertyName}プロパティがありません。", "OK");
                return;
            }
        }
        mat.SetTexture(TargetPropertyName, newTexture);
    }

    private void ApplyTexture()
    {
        if (!isPreviewing) return;
        originalTexture = null;
        isPreviewing = false;
        EditorUtility.DisplayDialog("成功", "テクスチャを適用しました。", "OK");
    }

    private void RevertTexture()
    {
        if (!isPreviewing) return;
        Material mat = GetTargetMaterial();
        if (mat != null)
        {
            if(originalTexture != null) mat.SetTexture(TargetPropertyName, (Texture)originalTexture);
            if(mat.HasProperty(UseTargetPropertyName))
            {
                mat.SetFloat(UseTargetPropertyName, originalUseTexValue);
            }
        }
        originalTexture = null;
        isPreviewing = false;
    }

    private void ClearGeneratedPreviews()
    {
        foreach (var tex in generatedPreviews) DestroyImmediate(tex);
        generatedPreviews.Clear();
        selectedGridIndex = -1;
        selectedPreviewTexture = null;
        ResetZoomAndPan();
    }

    private void OnDisable()
    {
        RevertTexture();
        ClearGeneratedPreviews();
    }
}
