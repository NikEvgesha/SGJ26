#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TileDescriptor = LittlePlanet.PlanetSystem.TileTopologyBuilder.TileDescriptor;

namespace LittlePlanet.PlanetSystem
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PlanetWorkshop : MonoBehaviour
    {
        const string Path = "Assets/Scenes/PlanetEditor.unity";
        enum Brush { Raise, Lower, Smooth, Level, Mountain, Landing }
        static readonly string[] Names = { "Поднять", "Опустить", "Сгладить", "Площадка", "Горы", "Высадка" };
        static readonly string[] Tips = {
            "Плавно поднять рельеф", "Плавно опустить рельеф", "Смягчить перепады между тайлами",
            "Задать ровную высоту в пределах кисти", "Поднять вершину с крутыми склонами",
            "Выбери сухой тайл в золотой полосе"
        };

        PlanetLayout map;
        List<TileDescriptor> grid;
        Mesh preview;
        Material material;
        MeshCollider picker;
        MeshRenderer ocean;
        Material waterMaterial;
        Mesh iceMesh;
        Material iceMaterial;
        Light sun;
        float iceThickness;
        [System.NonSerialized] bool showIce;
        bool showWater = true;
        int[] iceIndices;
        Vector3[] icePositions;
        Vector2[] iceUV;
        bool editingWater;
        Vector3[] positions;
        Vector2[] uv;
        int[] first, triangleTile;
        float[] previous;
        int wetCount;
        SceneView framingView;
        bool oldGrid;
        Brush brush;
        float radius = 14, strength = 1, level = 1;
        bool lines = true, expanded = true, painting;
        int stroke, lastTile = -1;
        Vector2 scroll;

        [MenuItem("Tools/Little Planet/Редактор планеты")]
        static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(Path);
        }

        [MenuItem("Tools/Little Planet/Редактор планеты", true)]
        static bool CanOpen() => !EditorApplication.isPlayingOrWillChangePlaymode;

        void OnEnable()
        {
            if (gameObject.scene.path != Path || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.delayCall += Initialize;
        }

        void Initialize()
        {
            if (!this || !isActiveAndEnabled || EditorApplication.isPlayingOrWillChangePlaymode) return;
            map = PlanetLayout.Active;
            grid = PlanetLayout.Grid();
            previous = new float[grid.Count];
            first = new int[grid.Count];
            var indices = new List<int>();
            var owners = new List<int>();
            int count = 0;
            foreach (var t in grid)
            {
                first[t.Index] = count;
                bool forward = Vector3.Dot(Vector3.Cross(t.Corners[0]-t.Center, t.Corners[1]-t.Center), t.Center) > 0;
                for (int j = 0; j < t.Corners.Length; j++)
                {
                    int a = count+1+j, b = count+1+(j+1)%t.Corners.Length;
                    indices.Add(count);
                    indices.Add(forward ? a : b);
                    indices.Add(forward ? b : a);
                    owners.Add(t.Index);
                }
                count += 1+t.Corners.Length;
            }
            triangleTile = owners.ToArray();
            positions = new Vector3[count];
            uv = new Vector2[count];
            preview = new Mesh { name = "Planet relief", hideFlags = HideFlags.HideAndDontSave };
            preview.MarkDynamic();
            preview.vertices = positions;
            preview.SetTriangles(indices, 0);
            material = new Material(Shader.Find("Hidden/LittlePlanet/Workshop")) { hideFlags = HideFlags.HideAndDontSave };
            var globe = EditorUtility.CreateGameObjectWithHideFlags("Terrain preview", HideFlags.HideAndDontSave,
                typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            globe.GetComponent<MeshFilter>().sharedMesh = preview;
            globe.GetComponent<MeshRenderer>().sharedMaterial = material;
            picker = globe.GetComponent<MeshCollider>();

            // Project the same triangle fan onto the water sphere. The brush still hits the bed.
            var sea = EditorUtility.CreateGameObjectWithHideFlags("Water preview", HideFlags.HideAndDontSave,
                typeof(MeshFilter), typeof(MeshRenderer));
            sea.transform.SetParent(globe.transform, false);
            sea.GetComponent<MeshFilter>().sharedMesh = preview;
            ocean = sea.GetComponent<MeshRenderer>();
            ocean.enabled = showWater;
            waterMaterial = new Material(material) { hideFlags = HideFlags.HideAndDontSave };
            ocean.sharedMaterial = waterMaterial;
            ReadSurfaceSettings();
            Refresh();
            Undo.undoRedoPerformed += AfterUndo;
            SceneView.duringSceneGui += Draw;
            if (Application.isBatchMode) return;
            framingView = EditorWindow.GetWindow<SceneView>();
            oldGrid = framingView.showGrid;
            framingView.showGrid = false;
            FocusPlanet(framingView);
        }

        // Read the same settings the crew will see, without switching the active scene.
        void ReadSurfaceSettings()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/SampleScene.unity");
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    var planet = root.GetComponentInChildren<Planet>();
                    if (planet && planet.OnSurface)
                    {
                        using var data = new SerializedObject(planet);
                        iceThickness = data.FindProperty("iceThickness").floatValue;
                    }
                    var light = root.GetComponentInChildren<Light>();
                    if (sun || !light || light.type != LightType.Directional) continue;
                    var go = EditorUtility.CreateGameObjectWithHideFlags("Ice preview sun", HideFlags.HideAndDontSave, typeof(Light));
                    go.transform.SetParent(picker.transform, false);
                    go.transform.rotation = light.transform.rotation;
                    sun = go.GetComponent<Light>();
                    sun.enabled = false;
                    sun.type = LightType.Directional;
                    sun.color = light.color;
                    sun.intensity = light.intensity;
                    sun.colorTemperature = light.colorTemperature;
                    sun.useColorTemperature = light.useColorTemperature;
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        void SetIceVisible(bool visible)
        {
            if (showIce == visible) return;
            if (visible && !iceMesh)
            {
                // Intact IceVolume quads are coplanar within each terrain triangle.
                // Split only at triangle edges to reproduce their flat normals.
                iceIndices = preview.triangles;
                icePositions = new Vector3[iceIndices.Length];
                iceUV = new Vector2[iceIndices.Length];
                var triangles = new int[iceIndices.Length];
                for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
                iceMesh = new Mesh { name = "Uncut ice", hideFlags = HideFlags.HideAndDontSave };
                iceMesh.MarkDynamic();
                iceMesh.vertices = icePositions;
                iceMesh.triangles = triangles;
                iceMaterial = new Material(Resources.Load<Shader>("CaveIce")) { hideFlags = HideFlags.HideAndDontSave };
            }
            showIce = visible;
            picker.GetComponent<MeshFilter>().sharedMesh = showIce ? iceMesh : preview;
            picker.GetComponent<MeshRenderer>().sharedMaterial = showIce ? iceMaterial : material;
            if (sun) sun.enabled = showIce;
            ocean.enabled = !showIce && showWater;
            Refresh();
        }

        void FocusPlanet(SceneView view)
        {
            view.in2DMode = false;
            // SceneView.size measures half the diagonal. The camera can still have
            // its previous aspect ratio on the first frame after opening a tab.
            float width = Mathf.Max(1, view.position.width);
            float height = Mathf.Max(1, view.position.height-30);
            float size = PlanetLayout.Radius * 1.14f * Mathf.Sqrt(width*width + height*height) / Mathf.Min(width,height);
            if (width < 620 || height < 240) expanded = false;
            view.LookAt(Vector3.zero, Quaternion.LookRotation(-grid[map.Landing].Center, Vector3.up), size, true, true);
            view.Focus();
        }

        void OnDisable()
        {
            EditorApplication.delayCall -= Initialize;
            SceneView.duringSceneGui -= Draw;
            Undo.undoRedoPerformed -= AfterUndo;
            if (painting) Finish();
            if (editingWater) FinishWaterEdit();
            if (framingView) framingView.showGrid = oldGrid;
            if (picker) DestroyImmediate(picker.gameObject);
            if (preview) DestroyImmediate(preview);
            if (iceMesh) DestroyImmediate(iceMesh);
            if (iceMaterial) DestroyImmediate(iceMaterial);
            if (material) DestroyImmediate(material);
            if (waterMaterial) DestroyImmediate(waterMaterial);
        }

        void AfterUndo()
        {
            Refresh();
            AssetDatabase.SaveAssetIfDirty(map);
        }

        void Refresh()
        {
            var heights = map.BuildHeights(grid);
            int i = 0;
            void Vertex(Vector3 p, float center)
            {
                Vector3 n = p.normalized;
                float height = heights[n];
                positions[i] = n*(PlanetLayout.Datum+height);
                if (showIce) positions[i] += positions[i].normalized * iceThickness;
                uv[i++] = new Vector2(center, height);
            }
            foreach (var tile in grid)
            {
                Vertex(tile.Center, 1);
                foreach (var c in tile.Corners) Vertex(c, 0);
            }
            picker.sharedMesh = null;
            if (showIce)
            {
                for (int j = 0; j < iceIndices.Length; j++)
                {
                    int src = iceIndices[j];
                    icePositions[j] = positions[src];
                    iceUV[j] = new Vector2(0, lines ? uv[src].x : 1);
                }
                iceMesh.vertices = icePositions;
                iceMesh.uv = iceUV;
                iceMesh.RecalculateNormals();
                iceMesh.RecalculateBounds();
                picker.sharedMesh = iceMesh;
            }
            else
            {
                preview.vertices = positions;
                preview.uv = uv;
                preview.RecalculateBounds();
                picker.sharedMesh = preview;
            }
            UpdateWater();
        }

        void UpdateWater()
        {
            waterMaterial.SetFloat("_WaterRadius", map.WaterRadius);
            waterMaterial.SetFloat("_WaterHeight", map.WaterRadius-PlanetLayout.Datum);
            wetCount = 0;
            foreach (var t in grid)
                if (map.Wet(t.Index)) wetCount++;
            SceneView.RepaintAll();
        }

        void ChangeWaterRadius(float value)
        {
            if (!editingWater)
            {
                Undo.RegisterCompleteObjectUndo(map, "Радиус воды");
                editingWater = true;
            }
            map.SetWaterRadius(value);
            EditorUtility.SetDirty(map);
            UpdateWater();
        }

        void FinishWaterEdit()
        {
            editingWater = false;
            AssetDatabase.SaveAssetIfDirty(map);
        }

        bool CanLand(int index) => !map.Wet(index) &&
            Mathf.Abs(grid[index].Center.normalized.y) < Mathf.Sin(PlanetLayout.Latitude*Mathf.Deg2Rad);

        void BeginStroke()
        {
            Undo.IncrementCurrentGroup();
            stroke = Undo.GetCurrentGroup();
            Undo.RegisterCompleteObjectUndo(map, Names[(int)brush]);
            painting = true;
            lastTile = -1;
        }

        void Stamp(int index)
        {
            if (index == lastTile) return;
            lastTile = index;
            if (brush == Brush.Landing)
            {
                if (!CanLand(index)) return;
                map.SetLanding(index);
            }
            else
            {
                if (brush == Brush.Smooth)
                    for (int i = 0; i < grid.Count; i++) previous[i] = map.Height(i);
                Vector3 center = grid[index].Center;
                foreach (var t in grid)
                {
                    float d = Vector3.Distance(t.Center, center);
                    if (d >= radius) continue;
                    float weight = Mathf.SmoothStep(1, 0, d/radius);
                    int i = t.Index;
                    float h = map.Height(i);
                    switch (brush)
                    {
                        case Brush.Raise: h += strength*weight; break;
                        case Brush.Lower: h -= strength*weight; break;
                        case Brush.Mountain: h += 5*strength*weight*weight; break;
                        case Brush.Level: h = level; break;
                        case Brush.Smooth:
                            float sum = 0;
                            foreach (int j in t.NeighborIndices) sum += previous[j];
                            h = Mathf.Lerp(h, sum/t.NeighborIndices.Length, weight*.8f);
                            break;
                    }
                    map.SetHeight(i, h);
                }
            }
            EditorUtility.SetDirty(map);
            Refresh();
        }

        void Finish()
        {
            painting = false;
            Undo.CollapseUndoOperations(stroke);
            AssetDatabase.SaveAssetIfDirty(map);
        }

        void Draw(SceneView view)
        {
            if (!picker || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var panel = new Rect(48, 12, Mathf.Clamp(view.position.width-60, 170, 256),
                expanded ? Mathf.Clamp(view.position.height-68, 84, 469) : 32);
            bool inside = panel.Contains(e.mousePosition);
            int target = -1;
            if (!inside && !e.alt && picker.Raycast(HandleUtility.GUIPointToWorldRay(e.mousePosition), out var hit, Mathf.Infinity))
                target = triangleTile[hit.triangleIndex];

            if (e.type == UnityEngine.EventType.Layout && !e.alt) HandleUtility.AddDefaultControl(id);
            if (e.type == UnityEngine.EventType.MouseMove) view.Repaint();
            if (e.type == UnityEngine.EventType.Repaint)
            {
                Vector3 landing = positions[first[map.Landing]];
                if (Vector3.Dot(landing,-view.camera.transform.forward) > 0)
                {
                    using var tint = new Handles.DrawingScope(map.Wet(map.Landing) ? Color.red : new Color(1,.82f,.24f));
                    float size = HandleUtility.GetHandleSize(landing)*.12f;
                    Handles.DrawWireDisc(landing,landing.normalized,size,2);
                    Handles.DrawLine(landing,landing+landing.normalized*size*2,3);
                    Handles.Label(landing, "   Высадка", EditorStyles.whiteBoldLabel);
                }
                if (target >= 0)
                {
                    Color color = brush == Brush.Landing && !CanLand(target) ? Color.red : Color.cyan;
                    using var tint = new Handles.DrawingScope(color);
                    foreach (var t in grid)
                    {
                        if (t.Index != target && (brush == Brush.Landing ||
                            (t.Center-grid[target].Center).sqrMagnitude >= radius*radius)) continue;
                        int start = first[t.Index]+1;
                        for (int j = 0; j < t.Corners.Length; j++)
                            Handles.DrawLine(positions[start+j], positions[start+(j+1)%t.Corners.Length], t.Index == target ? 2 : 1);
                    }
                }
            }
            if (e.type == UnityEngine.EventType.MouseDown && e.button == 0 && target >= 0 && GUIUtility.hotControl == 0)
            {
                GUIUtility.hotControl = id;
                BeginStroke();
                Stamp(target);
                e.Use();
            }
            if (painting && GUIUtility.hotControl == id)
            {
                if (e.type == UnityEngine.EventType.MouseDrag)
                {
                    if (target >= 0 && brush != Brush.Landing) Stamp(target);
                    e.Use();
                }
                else if (e.type == UnityEngine.EventType.MouseUp || e.type == UnityEngine.EventType.Ignore)
                {
                    GUIUtility.hotControl = 0;
                    Finish();
                    e.Use();
                }
            }

            Handles.BeginGUI();
            DrawPanel(view, panel, target);
            Handles.EndGUI();
            if (editingWater && (GUIUtility.hotControl == 0 || e.rawType == UnityEngine.EventType.MouseUp))
                FinishWaterEdit();
            if (inside && (e.isMouse || e.type == UnityEngine.EventType.ScrollWheel)) e.Use();
        }

        void DrawPanel(SceneView view, Rect rect, int target)
        {
            EditorGUI.DrawRect(rect, EditorGUIUtility.isProSkin ? new Color(.15f,.16f,.18f,.98f) : new Color(.82f,.84f,.86f,.98f));
            GUILayout.BeginArea(rect, EditorStyles.helpBox);
            if (GUILayout.Button(expanded ? "РЕЛЬЕФ ПЛАНЕТЫ     −" : Names[(int)brush]+"   ·   Кисти  +", EditorStyles.toolbarButton, GUILayout.Height(24)))
                expanded = !expanded;
            if (expanded)
            {
                using (new EditorGUI.DisabledScope(iceThickness <= 0))
                    SetIceVisible(GUILayout.Toggle(showIce, $"Показать лёд   ·   {iceThickness:0.##} м", GUILayout.Height(24)));
                scroll = GUILayout.BeginScrollView(scroll);
                GUILayout.Space(6);
                brush = (Brush)GUILayout.SelectionGrid((int)brush, Names, 2, GUILayout.Height(78));
                GUILayout.Label(Tips[(int)brush], EditorStyles.wordWrappedMiniLabel, GUILayout.Height(30));
                float old = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 82;
                using (new EditorGUI.DisabledScope(brush == Brush.Landing))
                    radius = EditorGUILayout.Slider("Кисть, м", radius, 2, 60);
                if (brush == Brush.Level)
                    level = EditorGUILayout.Slider("Высота, м", level, PlanetLayout.MinHeight, PlanetLayout.MaxHeight);
                else if (brush == Brush.Raise || brush == Brush.Lower || brush == Brush.Mountain)
                    strength = EditorGUILayout.Slider("Сила", strength, .1f, 4);
                else GUILayout.Space(EditorGUIUtility.singleLineHeight + 2);
                GUILayout.Space(6);
                GUILayout.BeginHorizontal();
                GUILayout.Label("ВОДНАЯ СФЕРА", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(showIce))
                {
                    bool waterVisible = GUILayout.Toggle(ocean.enabled, "Показать", GUILayout.Width(86));
                    if (!showIce) ocean.enabled = showWater = waterVisible;
                }
                GUILayout.EndHorizontal();
                EditorGUI.BeginChangeCheck();
                float water = EditorGUILayout.Slider("Радиус, м", map.WaterRadius,
                    PlanetLayout.Datum+PlanetLayout.MinHeight, PlanetLayout.Datum+PlanetLayout.MaxHeight);
                if (EditorGUI.EndChangeCheck()) ChangeWaterRadius(water);
                EditorGUIUtility.labelWidth = old;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("−1 см")) ChangeWaterRadius(map.WaterRadius-.01f);
                if (GUILayout.Button("Нулевой уровень")) ChangeWaterRadius(PlanetLayout.Datum);
                if (GUILayout.Button("+1 см")) ChangeWaterRadius(map.WaterRadius+.01f);
                GUILayout.EndHorizontal();
                string info = $"Под водой центров тайлов    {wetCount} / {grid.Count}";
                if (target >= 0)
                {
                    float h = map.GroundRadius(target)-map.WaterRadius;
                    info = $"Тайл {target}   ·   {(h < 0 ? "Глубина" : "Над водой")} {Mathf.Abs(h):0.00} м";
                }
                GUILayout.Label(info, EditorStyles.miniLabel);
                if (map.Wet(map.Landing))
                    EditorGUILayout.HelpBox("Высадка под водой. Перенеси её на сушу или подними площадку.", MessageType.Warning);
                GUILayout.BeginHorizontal();
                bool show = GUILayout.Toggle(lines, "Сетка", GUILayout.Width(80));
                if (show != lines)
                {
                    lines = show;
                    material.SetFloat("_Grid", lines ? 1 : 0);
                    waterMaterial.SetFloat("_Grid", lines ? 1 : 0);
                    if (showIce) Refresh();
                    SceneView.RepaintAll();
                }
                if (GUILayout.Button("К высадке")) FocusPlanet(view);
                GUILayout.EndHorizontal();
                GUILayout.Space(5);
                GUILayout.Label("ЛКМ — кисть  ·  Alt + ЛКМ — вращение\nКолесо — масштаб  ·  СКМ — сдвиг\nCtrl + Z / Ctrl + Y — отмена и повтор", EditorStyles.miniLabel);
                EditorGUILayout.HelpBox(showIce
                    ? "Лёд в начале смены. Кисти меняют рельеф под ним. Сними флажок, чтобы увидеть воду."
                    : "Автосохранение. Показан уровень воды при открытии после таяния 0,25 % льда.", MessageType.Info);
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();
        }
    }
}
#endif
