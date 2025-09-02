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
    private List<Texture2D> eyeTextures = new List<Texture2D>();
    private List<GUIContent> _textureListForDisplay = new List<GUIContent>();
    private Vector2 scrollPosition;

    private Texture originalTexture;
    private float originalUseTexValue;
    private bool isPreviewing = false;
    private bool _wasTextureOriginallySet = false; // Flag to check if texture existed before preview
    private bool _isPreviewingDisabledState = false; // Flag for when previewing the 'disabled' state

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

    // Folder paths per property
    private string[] _textureFolderPaths = new string[3];

    // Overwrite Warning Settings
    private const string ShowOverwriteWarningKey = "EyeTexturePreview.ShowOverwriteWarning";
    private bool _showOverwriteWarning = true;

    [MenuItem("Yamagen/Eye Texture Preview")]
    public static void ShowWindow()
    {
        EyeTexturePreviewEditor window = GetWindow<EyeTexturePreviewEditor>("アイテクスチャ プレビュー");
        window.minSize = new Vector2(800, 600);
    }
    
    private void OnEnable()
    {
        _showOverwriteWarning = EditorPrefs.GetBool(ShowOverwriteWarningKey, true);
        for (int i = 0; i < propertyInternalNames.Length; i++)
        {
            _textureFolderPaths[i] = EditorPrefs.GetString(GetFolderPrefKey(i), string.Empty);
        }
        LoadTextures();
    }

    private void OnGUI()
    {
        GUILayout.Label("アイテクスチャ プレビューツール", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("1. RendererとTexture Folderをセットします.\n" +
                            "2. 「プレビューを生成」ボタンでプレビューを生成します。\n" +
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

        // Texture Folder Object Field
        string currentFolderPath = _textureFolderPaths[selectedPropertyIndex];
        DefaultAsset currentFolderAsset = string.IsNullOrEmpty(currentFolderPath) ? null : AssetDatabase.LoadAssetAtPath<DefaultAsset>(currentFolderPath);

        EditorGUI.BeginChangeCheck();
        DefaultAsset newFolderAsset = (DefaultAsset)EditorGUILayout.ObjectField("Texture Folder", currentFolderAsset, typeof(DefaultAsset), false);
        if (EditorGUI.EndChangeCheck())
        {
            string newPath = newFolderAsset != null ? AssetDatabase.GetAssetPath(newFolderAsset) : string.Empty;
            _textureFolderPaths[selectedPropertyIndex] = newPath;
            EditorPrefs.SetString(GetFolderPrefKey(selectedPropertyIndex), newPath);
            LoadTextures();
            ClearGeneratedPreviews();
        }

        // Advanced Settings Foldout
        advancedSettingsFoldout = EditorGUILayout.Foldout(advancedSettingsFoldout, "アドバンス設定");
        if (advancedSettingsFoldout)
        {
            EditorGUI.indentLevel++;
            
            EditorGUI.BeginChangeCheck();
            int newPropertyIndex = EditorGUILayout.Popup("Target Property", selectedPropertyIndex, propertyDisplayNames);
            if (EditorGUI.EndChangeCheck())
            {
                RevertTexture();
                selectedPropertyIndex = newPropertyIndex;
                LoadTextures(); // Reload textures for the new property
                ClearGeneratedPreviews();
            }
            
            EditorGUI.BeginChangeCheck();
            _showOverwriteWarning = EditorGUILayout.Toggle("上書き前に確認する", _showOverwriteWarning);
            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetBool(ShowOverwriteWarningKey, _showOverwriteWarning);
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
        int newSelection = -1;

        if (generatedPreviews.Count > 0)
        {
            newSelection = GUILayout.SelectionGrid(selectedGridIndex, generatedPreviews.ToArray(), gridWidth, GetGridStyle());
            if (newSelection != selectedGridIndex)
            {
                selectedGridIndex = newSelection;
                selectedPreviewTexture = generatedPreviews[selectedGridIndex];
                if (selectedGridIndex == 0)
                {
                    PreviewDisabledState();
                }
                else
                {
                    PreviewTexture(eyeTextures[selectedGridIndex - 1]);
                }
            }
        }
        else
        {
            newSelection = GUILayout.SelectionGrid(selectedGridIndex, _textureListForDisplay.ToArray(), gridWidth, GetGridStyle());
            if (newSelection != selectedGridIndex)
            {
                selectedGridIndex = newSelection;
                if (selectedGridIndex == 0)
                {
                    PreviewDisabledState();
                    selectedPreviewTexture = null; 
                }
                else if (selectedGridIndex > 0 && (selectedGridIndex - 1) < eyeTextures.Count)
                {
                    Texture2D tex = eyeTextures[selectedGridIndex - 1];
                    PreviewTexture(tex);
                    selectedPreviewTexture = tex;
                }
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

    private string GetFolderPrefKey(int index)
    {
        if (index < 0 || index >= propertyInternalNames.Length) return string.Empty;
        return $"EyeTexturePreview.TextureFolder.{propertyInternalNames[index]}";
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

    private Texture2D RenderPreview(Camera cam, Material mat)
    {
        SceneView.RepaintAll();
        cam.Render();
        RenderTexture rt = cam.targetTexture;
        Texture2D screenshot = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        RenderTexture.active = rt;
        screenshot.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        screenshot.Apply();
        RenderTexture.active = null;
        return screenshot;
    }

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
        if(hasUseProp) { originalUseValue = mat.GetFloat(UseTargetPropertyName); }

        // 1. Generate preview for the disabled state
        EditorUtility.DisplayProgressBar("プレビュー生成中", "無効状態を生成中...", 0f);
        if(hasUseProp) { mat.SetFloat(UseTargetPropertyName, 0f); }
        mat.SetTexture(TargetPropertyName, null);
        generatedPreviews.Add(RenderPreview(cam, mat));

        // 2. Generate previews for each texture
        if(hasUseProp) { mat.SetFloat(UseTargetPropertyName, 1f); }
        for (int i = 0; i < eyeTextures.Count; i++)
        {
            EditorUtility.DisplayProgressBar("プレビュー生成中", "処理中: " + eyeTextures[i].name + "...", (float)(i + 1) / (eyeTextures.Count + 1));
            mat.SetTexture(TargetPropertyName, eyeTextures[i]);
            generatedPreviews.Add(RenderPreview(cam, mat));
        }
        
        // 3. Cleanup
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
        string defaultName = (selectedGridIndex == 0) ? "Disabled.png" : eyeTextures[selectedGridIndex - 1].name + ".png";
        string path = EditorUtility.SaveFilePanel("選択中のプレビューを保存", "", defaultName, "png");
        if (string.IsNullOrEmpty(path)) return;
        byte[] pngData = selectedPreviewTexture.EncodeToPNG();
        File.WriteAllBytes(path, pngData);
        EditorUtility.DisplayDialog("成功", "プレビューを保存しました: " + path, "OK");
    }

    private GUIStyle GetGridStyle() { GUIStyle style = new GUIStyle(GUI.skin.button); style.imagePosition = ImagePosition.ImageAbove; style.fixedWidth = 100; style.fixedHeight = 100; return style; }
    
    private void UpdateTextureDisplayList()
    {
        _textureListForDisplay.Clear();
        _textureListForDisplay.Add(new GUIContent("無効", "テクスチャを無効化します"));
        foreach(var tex in eyeTextures)
        {
            _textureListForDisplay.Add(new GUIContent(tex));
        }
    }

    private void LoadTextures() 
    {
        eyeTextures.Clear();
        if (selectedPropertyIndex < 0 || selectedPropertyIndex >= _textureFolderPaths.Length) 
        {
            UpdateTextureDisplayList();
            return;
        }
        string folderPath = _textureFolderPaths[selectedPropertyIndex];
        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
        {
            UpdateTextureDisplayList();
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folderPath });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture != null) eyeTextures.Add(texture);
        }
        UpdateTextureDisplayList();
    }

    private void StartPreview()
    {
        if (isPreviewing) return;
        Material mat = GetTargetMaterial();
        if (mat == null) return;
        if (!mat.HasProperty(TargetPropertyName))
        {
            EditorUtility.DisplayDialog("エラー", $"選択中のマテリアルに{TargetPropertyName}プロパティがありません。", "OK");
            return;
        }
        originalTexture = mat.GetTexture(TargetPropertyName);
        _wasTextureOriginallySet = originalTexture != null;
        if (mat.HasProperty(UseTargetPropertyName))
        {
            originalUseTexValue = mat.GetFloat(UseTargetPropertyName);
        }
        isPreviewing = true;
    }

    private void PreviewDisabledState()
    {
        _isPreviewingDisabledState = true;
        Material mat = GetTargetMaterial();
        if (mat == null) return;
        
        StartPreview();
        if(mat.HasProperty(UseTargetPropertyName)) mat.SetFloat(UseTargetPropertyName, 0f);
        mat.SetTexture(TargetPropertyName, null);
    }

    private void PreviewTexture(Texture2D newTexture)
    {
        _isPreviewingDisabledState = false;
        Material mat = GetTargetMaterial();
        if (mat == null) return;

        StartPreview();
        if(mat.HasProperty(UseTargetPropertyName)) mat.SetFloat(UseTargetPropertyName, 1f);
        mat.SetTexture(TargetPropertyName, newTexture);
    }

    private void ApplyTexture()
    {
        if (!isPreviewing) return;

        if (_wasTextureOriginallySet && _showOverwriteWarning)
        {
            int dialogResult = EditorUtility.DisplayDialogComplex(
                "テクスチャの上書き確認",
                "既にテクスチャが設定されています。上書きしますか？",
                "はい",
                "いいえ",
                "はい（今後確認しない）");

            switch (dialogResult)
            {
                case 0: // はい
                    FinalizeApply();
                    break;
                case 1: // いいえ
                    return;
                case 2: // はい（今後確認しない）
                    _showOverwriteWarning = false;
                    EditorPrefs.SetBool(ShowOverwriteWarningKey, _showOverwriteWarning);
                    FinalizeApply();
                    break;
            }
        }
        else
        {
            FinalizeApply();
        }
    }

    private void FinalizeApply()
    {
        Material mat = GetTargetMaterial();
        if (mat != null && _isPreviewingDisabledState)
        {
            if(mat.HasProperty(UseTargetPropertyName)) mat.SetFloat(UseTargetPropertyName, 0f);
            mat.SetTexture(TargetPropertyName, null);
        }

        originalTexture = null; 
        isPreviewing = false;
        _wasTextureOriginallySet = false;
        _isPreviewingDisabledState = false;
        EditorUtility.DisplayDialog("成功", "設定を適用しました。", "OK");
    }

    private void RevertTexture()
    {
        if (!isPreviewing) return;
        Material mat = GetTargetMaterial();
        if (mat != null)
        {
            mat.SetTexture(TargetPropertyName, (Texture)originalTexture);
            if(mat.HasProperty(UseTargetPropertyName))
            {
                mat.SetFloat(UseTargetPropertyName, originalUseTexValue);
            }
        }
        originalTexture = null;
        isPreviewing = false;
        _wasTextureOriginallySet = false;
        _isPreviewingDisabledState = false;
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
