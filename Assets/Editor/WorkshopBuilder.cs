#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Строит сцену цеха ЛР1 «с нуля»: комната, станок ЧПУ CNC-001, два манипулятора,
/// входной/выходной конвейеры, тележка (AGV) с маршрутом, стеллажи и вспомогательное
/// оборудование, префаб детали и wiring всех компонентов + оркестратора.
///
/// Запуск из меню: Workshop -> Build Scene
/// Или в batch-режиме:
///   Unity.exe -batchmode -quit -projectPath <путь_к_проекту> -executeMethod WorkshopBuilder.Build
///
/// Повторный запуск идемпотентен: материалы и префаб переиспользуются, сцена перезаписывается.
/// </summary>
public static class WorkshopBuilder
{
    const string ScenePath = "Assets/Scenes/Workshop.unity";
    const string PrefabPath = "Assets/Prefabs/Part.prefab";

    // Материалы (статические, заполняются в Build)
    static Material _floor, _wall, _machine, _light, _accent, _beltMat, _part,
                   _cart, _steel, _dark, _green, _screen, _wood, _red, _mill;

    [MenuItem("Workshop/Build Scene")]
    public static void Build()
    {
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets", "Scenes");
        EnsureFolder("Assets", "Prefabs");

        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        _floor   = MakeMat("MatFloor",   new Color(0.34f, 0.35f, 0.37f));
        _wall    = MakeMat("MatWall",    new Color(0.78f, 0.79f, 0.81f));
        _machine = MakeMat("MatMachine", new Color(0.22f, 0.27f, 0.33f));
        _light   = MakeMat("MatMachineLight", new Color(0.85f, 0.86f, 0.88f));
        _accent  = MakeMat("MatAccent",  new Color(0.95f, 0.68f, 0.10f));
        _beltMat = MakeMat("MatBelt",    new Color(0.13f, 0.13f, 0.14f));
        _part    = MakeMat("MatPart",    new Color(0.76f, 0.79f, 0.83f), 0.9f, 0.65f); // серебристые цилиндры
        _cart    = MakeMat("MatCart",    new Color(0.18f, 0.44f, 0.78f));
        _red     = MakeMat("MatRedLight", new Color(0.85f, 0.12f, 0.12f), 0.1f, 0.5f);
        _steel   = MakeMat("MatSteel",   new Color(0.55f, 0.57f, 0.60f));
        _dark    = MakeMat("MatDark",    new Color(0.10f, 0.10f, 0.11f));
        _green   = MakeMat("MatGreenLight", new Color(0.15f, 0.90f, 0.25f));
        _screen  = MakeMat("MatScreen",  new Color(0.10f, 0.75f, 0.95f));
        _wood    = MakeMat("MatWood",    new Color(0.45f, 0.30f, 0.18f));

        BuildRoom();

        CncMachine machine = BuildMachine();
        RobotArm armIn  = BuildArm("ArmIn",  new Vector3(-1.6f, 0, 4.5f));
        RobotArm armOut = BuildArm("ArmOut", new Vector3(1.6f, 0, 4.5f));
        ConveyorBelt infeed  = BuildConveyor("ConveyorIn",  new Vector3(-8.25f, 0.45f, 4.2f));
        ConveyorBelt outfeed = BuildConveyor("ConveyorOut", new Vector3(8.25f, 0.45f, 4.2f));

        // --- Тележка: погрузчик (внешний ассет, CC-BY) + маршрут по цеху ---
        GameObject route = new GameObject("Route");
        Vector3[] wpPos =
        {
            new Vector3(13.6f, 0, 2.6f),    // 0: станция погрузки (у конца выходного конвейера, вилы не задевают ленту)
            new Vector3(16.8f, 0, 2.7f),
            new Vector3(16.8f, 0, 10.8f),
            new Vector3(-8f, 0, 10.2f),     // 3: станция выгрузки (у стеллажа-накопителя)
            new Vector3(-16.8f, 0, 10.8f),
            new Vector3(-16.8f, 0, 2.7f),
        };
        Transform[] wps = new Transform[wpPos.Length];
        for (int i = 0; i < wpPos.Length; i++)
            wps[i] = Empty("WP" + i, wpPos[i], route.transform).transform;

        GameObject cartGo = new GameObject("Cart");
        cartGo.transform.position = wpPos[0];
        GameObject forklift = PlaceModel("Assets/Models/Forklift.fbx", wpPos[0], 2.9f, 0f, true, 90f);
        if (forklift != null) forklift.transform.SetParent(cartGo.transform, true);
        // Посадочные места цилиндров на вилах погрузчика (2 колонки x 2 ряда).
        // Ряды разнесены на 0.6 м — цилиндры Ø0.5 не касаются друг друга.
        Transform[] cartSlotsArr = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0) ? -0.33f : 0.33f;
            float z = -(0.7f + 0.6f * (i / 2));
            cartSlotsArr[i] = Empty("CartSlot" + i, new Vector3(x, 0.35f, z), cartGo.transform).transform;
        }

        CartMover cart = cartGo.AddComponent<CartMover>();
        cart.waypoints = wps;
        cart.speed = 2.4f;   // ускоренная тележка (x2 к прежней 1.2)
        cart.dwellTime = 2.5f;

        ShelfRack rack = BuildDecor();

        // --- Префаб детали ---
        GameObject partGo = Cyl("Part", 0.5f, 0.4f, new Vector3(0, 0.2f, 0), _part, null);
        PrefabUtility.SaveAsPrefabAsset(partGo, PrefabPath);
        Object.DestroyImmediate(partGo);

        // --- Диагностика (env-переменные, в обычном сцене отсутствуют) ---
        // CDM_TESTLOAD=1: три цилиндра на вилах — проверка, что слоты стоят на вилах.
        if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("CDM_TESTLOAD")))
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            for (int i = 0; i < 3; i++)
            {
                GameObject go = Object.Instantiate(prefab, cartSlotsArr[i]);
                go.transform.localPosition = Vector3.zero;
                go.name = "TestPart" + i;
            }
        }
        // CDM_MARKERS=1: цветные маркеры сторон света вокруг тележки — проверка ориентации камеры.
        if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("CDM_MARKERS")))
        {
            Vector3 c = wpPos[0];
            Box("MarkXp", new Vector3(0.5f, 1f, 0.5f), c + new Vector3(2.5f, 0.5f, 0f), MakeMat("MatDbgRed", new Color(1f, 0f, 0f), 0f, 1f));
            Box("MarkXn", new Vector3(0.5f, 1f, 0.5f), c + new Vector3(-2.5f, 0.5f, 0f), MakeMat("MatDbgBlue", new Color(0f, 0f, 1f), 0f, 1f));
            Box("MarkZp", new Vector3(0.5f, 1f, 0.5f), c + new Vector3(0f, 0.5f, 2.5f), MakeMat("MatDbgGreen", new Color(0f, 1f, 0f), 0f, 1f));
            Box("MarkZn", new Vector3(0.5f, 1f, 0.5f), c + new Vector3(0f, 0.5f, -2.5f), MakeMat("MatDbgYellow", new Color(1f, 1f, 0f), 0f, 1f));
        }

        // --- Оркестратор ячейки ---
        GameObject ctrlGo = new GameObject("WorkshopController");
        WorkshopController ctrl = ctrlGo.AddComponent<WorkshopController>();
        ctrl.machine = machine;
        ctrl.armIn = armIn;
        ctrl.armOut = armOut;
        ctrl.infeed = infeed;
        ctrl.outfeed = outfeed;
        ctrl.cart = cart;
        ctrl.cartSlots = cartSlotsArr;
        ctrl.rack = rack;
        ctrl.partPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        ctrl.spawnLocal = new Vector3(-4.3f, 0.44f, 0f);
        ctrl.pickPos = infeed.transform.position + new Vector3(infeed.endLocalX, 0.44f, 0f);
        ctrl.machineInPos = new Vector3(0f, 1.85f, 5.7f); // внутри корпуса (грань -Z на 4.82, глубина до 7.17)
        ctrl.placeOutPos = outfeed.transform.position + new Vector3(-4.4f, 0.44f, 0f);
        ctrl.loadStationIndex = 0;
        ctrl.unloadStationIndex = 3;
        ctrl.outfeedCapacity = 4;
        ctrl.maxParts = 6;
        ctrl.spawnInterval = 4f;

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
        Debug.Log("[WorkshopBuilder] Сцена цеха собрана: " + ScenePath);
    }

    /// Batch-проверка: собрать сцену и снять вид камеры в PNG (без открытия редактора).
    /// Путь к снимку — из переменной окружения CDM_SHOT (или по умолчанию _shots/lab1.png).
    public static void BuildAndCapture()
    {
        string outPng = System.Environment.GetEnvironmentVariable("CDM_SHOT");
        if (string.IsNullOrEmpty(outPng)) outPng = "C:/Users/utesh/labs/_shots/lab1.png";

        Build();
        Camera cam = Camera.main;
        if (cam == null) { Debug.LogError("[WorkshopBuilder] Камера не найдена для снимка."); return; }

        int w = 1280, h = 800;
        string views = System.Environment.GetEnvironmentVariable("CDM_VIEWS");
        string[] viewList = string.IsNullOrEmpty(views)
            ? new[] { outPng }
            : views.Split(';');
        foreach (string v in viewList)
        {
            // v = путь.png или путь.png|px,py,pz|tx,ty,tz (камера для этого снимка)
            string[] parts = v.Split('|');
            string path = parts[0];
            if (parts.Length == 3)
            {
                Vector3 eye = ParseVec3(parts[1]);
                Vector3 aim = ParseVec3(parts[2]);
                cam.transform.position = eye;
                cam.transform.rotation = Quaternion.LookRotation((aim - eye).normalized);
            }
            RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = prevActive;
            cam.targetTexture = prevTarget;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Debug.Log("[WorkshopBuilder] Скриншот сохранён: " + path);
        }
    }

    static Vector3 ParseVec3(string s)
    {
        string[] c = s.Split(',');
        return new Vector3(
            float.Parse(c[0], System.Globalization.CultureInfo.InvariantCulture),
            float.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture),
            float.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture));
    }

    // ---------------- Помощники ----------------

    static void EnsureFolder(string parent, string name)
    {
        string path = parent + "/" + name;
        if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, name);
    }

    static Material MakeMat(string name, Color color, float metallic = 0.05f, float gloss = 0.4f)
    {
        string path = "Assets/Materials/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (mat == null)
        {
            Shader shader = Shader.Find("Standard")
                         ?? Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Diffuse");
            if (shader == null)
            {
                Debug.LogError("[WorkshopBuilder] Не найден подходящий шейдер (Standard/URP Lit/Diffuse).");
                return null;
            }
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }

        // свойства применяются и к уже существующему материалу (идемпотентное обновление)
        mat.color = color;
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", gloss);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        return mat;
    }

    static GameObject MakePrimitive(string name, PrimitiveType type, Vector3 localScale,
                                    Vector3 localPos, Material mat, Transform parent,
                                    Quaternion localRot = default)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        if (localRot != Quaternion.identity) go.transform.localRotation = localRot;
        if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static GameObject Box(string name, Vector3 scale, Vector3 pos, Material mat,
                          Transform parent = null, Quaternion rot = default)
        => MakePrimitive(name, PrimitiveType.Cube, scale, pos, mat, parent, rot);

    static GameObject Cyl(string name, float diameter, float height, Vector3 pos, Material mat,
                          Transform parent = null, Quaternion rot = default)
        => MakePrimitive(name, PrimitiveType.Cylinder, new Vector3(diameter, height, diameter), pos, mat, parent, rot);

    static GameObject Empty(string name, Vector3 localPos, Transform parent = null)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go;
    }

    /// Загружает внешнюю модель (FBX/OBJ), нормализует масштаб (длинная горизонтальная
    /// ось -> X, targetWidth метров) и ставит на пол в worldPos. Null — если ассет не импортирован.
    /// fixRoll: если модель «лежит на боку» (перевёрнутая ось вверх), поднять её,
    /// выбрав знак roll вокруг продольной оси по максимуму высоты.
    static GameObject PlaceModel(string assetPath, Vector3 worldPos, float targetWidth, float yawDeg, bool fixRoll = false, float postYaw = 0f)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefab == null)
        {
            Debug.LogWarning("[WorkshopBuilder] Модель не импортирована: " + assetPath);
            return null;
        }

        GameObject go = Object.Instantiate(prefab);
        go.name = prefab.name;
        go.transform.position = worldPos;
        if (!Mathf.Approximately(yawDeg, 0f)) go.transform.Rotate(0f, yawDeg, 0f);

        if (fixRoll)
        {
            Bounds b0 = GetBounds(go);
            Quaternion r0 = go.transform.rotation;
            go.transform.Rotate(90f, 0, 0);
            Bounds bp = GetBounds(go);
            if (bp.size.y < b0.size.y)
            {
                go.transform.rotation = r0;
                go.transform.Rotate(-90f, 0, 0);
                Bounds bm = GetBounds(go);
                if (bm.size.y < b0.size.y) go.transform.rotation = r0;
            }
        }

        Bounds b = GetBounds(go);
        if (b.size.z > b.size.x)
        {
            go.transform.Rotate(0f, 90f, 0f);
            b = GetBounds(go);
        }
        float scale = targetWidth / Mathf.Max(b.size.x, 0.001f);
        go.transform.localScale = go.transform.localScale * scale;
        b = GetBounds(go);
        // центровка по X/Z в worldPos и посадка низа на пол
        go.transform.position += new Vector3(worldPos.x - b.center.x, -b.min.y, worldPos.z - b.center.z);
        if (!Mathf.Approximately(postYaw, 0f))
        {
            // доворот вокруг центра после нормализации (выбор «куда смотрит нос»)
            b = GetBounds(go);
            go.transform.RotateAround(b.center, Vector3.up, postYaw);
            b = GetBounds(go);
            go.transform.position += new Vector3(worldPos.x - b.center.x, 0f, worldPos.z - b.center.z);
        }
        return go;
    }

    static Bounds GetBounds(GameObject go)
    {
        Bounds b = new Bounds();
        bool first = true;
        foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (first) { b = mr.bounds; first = false; }
            else b.Encapsulate(mr.bounds);
        }
        return b;
    }

    // ---------------- Отдельные объекты сцены ----------------

    static void BuildRoom()
    {
        Box("Floor", new Vector3(44, 0.2f, 28), new Vector3(0, -0.1f, 0), _floor);
        Box("WallBack", new Vector3(44, 6, 0.4f), new Vector3(0, 3, 13.9f), _wall);
        Box("WallLeft", new Vector3(0.4f, 6, 28), new Vector3(-21.8f, 3, 0), _wall);
        Box("WallRight", new Vector3(0.4f, 6, 28), new Vector3(21.8f, 3, 0), _wall);

        // Жёлтая разметка безопасности
        Box("SafetyLine1", new Vector3(26, 0.02f, 0.25f), new Vector3(0, 0.012f, 2.2f), _accent);
        Box("SafetyLine2", new Vector3(26, 0.02f, 0.25f), new Vector3(0, 0.012f, -3.2f), _accent);

        // Камера и свет
        GameObject cam = GameObject.Find("Main Camera");
        if (cam != null)
        {
            // Ракурс «обзор цеха» с юго-запада: станок в центре, конвейеры по бокам
            cam.transform.position = new Vector3(-11f, 8.5f, -9.5f);
            cam.transform.LookAt(new Vector3(1.5f, 0.8f, 4.8f));
        }
        GameObject sun = GameObject.Find("Directional Light");
        if (sun != null) sun.transform.rotation = Quaternion.Euler(50, -30, 0);

        GameObject cellLightGo = new GameObject("CellLight");
        cellLightGo.transform.position = new Vector3(0, 5.5f, 3);
        Light l = cellLightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 22;
        l.intensity = 2.5f;
        l.color = new Color(1f, 0.96f, 0.88f);
    }

    /// Ориентация модели станка: 180° — поворот по просьбе пользователя, чтобы
    /// дверной проём смотрел в сторону манипуляторов/конвейеров (грань -Z).
    const float MachineYaw = 180f;

    static CncMachine BuildMachine()
    {
        GameObject root = new GameObject("CNC-001");
        root.transform.position = new Vector3(0, 0, 6);

        // Реальная модель вертикального фрезеровочного центра (CAD-модель «в стиле
        // Haas Mini Mill», публичный репозиторий muksedulmumin/CNC-Mini-Mill-SolidWorks,
        // STL сконвертирован в OBJ). Дверь/шпиндель у неё — часть меша, не анимируются.
        // ВАЖНО: yaw передаём через postYaw (после нормализации): авто-разворот по
        // «длинной оси» внутри PlaceModel гасит yaw у почти квадратного основания.
        // Новая модель пользователя (haas-tm0-3-axis-mill, экспорт Blender, FBX).
        // Ширина 2.4 м: при 3.6 м станок 5 м в высоту и дверь вне досягаемости манипулятора.
        GameObject mill = PlaceModel("Assets/Models/HaasTM0.fbx", new Vector3(0, 0, 6), 2.4f, 0f, true, MachineYaw);
        if (mill != null)
        {
            mill.transform.SetParent(root.transform, true);
            // FBX из SolidWorks/Blender тащит свои камеры («SOLIDWORKS Viewport»,
            // «Default Camera», «Camera»…) — удаляем, чтобы не мусорить в сцене и
            // не путать Camera.main.
            foreach (Camera c in mill.GetComponentsInChildren<Camera>(true))
                Object.DestroyImmediate(c);
            foreach (AudioListener al in mill.GetComponentsInChildren<AudioListener>(true))
                Object.DestroyImmediate(al);
            // Матовый светло-серый, как на референсном рендере CAD-модели.
            // Монотонный тёмно-зелёный по запросу: свои материалы FBX не сохраняем.
            _mill = MakeMat("MatMill", new Color(0.13f, 0.30f, 0.18f), 0.02f, 0.4f);
            int total = 0;
            foreach (MeshRenderer mr in mill.GetComponentsInChildren<MeshRenderer>(true))
            {
                total++;
                mr.sharedMaterial = _mill;
            }
            Debug.Log("[WorkshopBuilder] mill renderers=" + total + " (all dark green)");
            Bounds b = GetBounds(mill);

            // Дверца в FBX — отдельный меш. Вешаем её на петлю ( DoorHinge ),
            // чтобы CncMachine.SetDoor реально открывала дверь и gripper
            // загружал цилиндр внутрь корпуса, а не тыкался в глухую стенку.
            MeshRenderer doorMR = null;
            foreach (MeshRenderer mr in mill.GetComponentsInChildren<MeshRenderer>(true))
            {
                Bounds db = mr.bounds;
                // дверца: тонкая по Z, высокая (~2 м), стоит у передней грани (min z цеха ~4.8)
                if (db.size.z < 0.6f && db.size.y > 1.6f && db.min.y > 0.5f && db.max.z < 6.0f)
                    doorMR = mr;
            }
            Transform doorHinge = null;
            if (doorMR != null)
            {
                Bounds db = doorMR.bounds;
                doorHinge = new GameObject("DoorHinge").transform;
                doorHinge.SetParent(root.transform, false);
                doorHinge.position = new Vector3(db.min.x, db.center.y, db.center.z);
                doorMR.transform.SetParent(doorHinge, true);
                Debug.Log("[WorkshopBuilder] door pivot: " + doorHinge.position + " doorBounds=" + db);
            }
            else Debug.LogWarning("[WorkshopBuilder] door mesh not found, door stays static");

            // Сигнальная башня на крыше станка: красный / жёлтый / зелёный.
            // Ставим на верхний срез корпуса (0.72 от общей высоты — ниже мачты),
            // с запасом 5 см в корпус, чтобы башня касалась станка, а не парила.
            float cabTop = b.min.y + b.size.y * 0.72f - 0.05f;
            Vector3 topWorld = new Vector3(b.center.x + b.size.x * 0.30f, cabTop, b.center.z + b.size.z * 0.25f);
            Vector3 top = root.transform.InverseTransformPoint(topWorld);
            Cyl("LightPole", 0.07f, 0.3f, top + new Vector3(0f, 0.15f, 0f), _dark, root.transform);
            Cyl("LampRed", 0.22f, 0.2f, top + new Vector3(0f, 0.40f, 0f), _red, root.transform);
            Cyl("LampYellow", 0.22f, 0.2f, top + new Vector3(0f, 0.62f, 0f), _accent, root.transform);
            GameObject millLamp = Cyl("StatusLight", 0.22f, 0.2f, top + new Vector3(0f, 0.84f, 0f), _green, root.transform);

            CncMachine millM = root.AddComponent<CncMachine>();
            millM.statusLight = millLamp.GetComponent<MeshRenderer>();
            if (doorHinge != null) millM.door = doorHinge;
            return millM;
        }

        // --- Fallback: процедурный станок (если модель не импортирована) ---
        Transform t = root.transform;

        Box("Body", new Vector3(4.6f, 3.2f, 3.4f), new Vector3(0, 1.6f, 0), _machine, t);
        Box("TopStripe", new Vector3(4.62f, 0.24f, 3.42f), new Vector3(0, 3.32f, 0), _accent, t);
        Box("DoorFrame", new Vector3(2.7f, 2.5f, 0.16f), new Vector3(0, 1.35f, -1.78f), _light, t);

        // Пьедестал и защитные элементы
        Box("Plinth", new Vector3(4.75f, 0.28f, 3.55f), new Vector3(0, 0.14f, 0), _dark, t);
        Box("HazardStripe", new Vector3(4.62f, 0.16f, 3.42f), new Vector3(0, 0.36f, 0), _accent, t);

        // Распашная дверь: pivot у левого края, дверца смещена вправо от петли
        Transform pivot = Empty("DoorPivot", new Vector3(-1.15f, 1.35f, -1.70f), t).transform;
        GameObject door = Box("Door", new Vector3(2.3f, 2.1f, 0.12f), new Vector3(1.15f, 0, 0), _light, pivot);
        Box("DoorWindow", new Vector3(1.3f, 1.1f, 0.06f), new Vector3(0, 0.15f, -0.07f), _dark, door.transform);
        Box("DoorHandle", new Vector3(0.08f, 0.5f, 0.1f), new Vector3(0.95f, 0, -0.12f), _dark, door.transform);

        // Рёбра жёсткости по бокам, ventilation grille сзади, шильдик
        for (int i = 0; i < 3; i++)
        {
            float z = -1.0f + i * 1.0f;
            Box("RibL" + i, new Vector3(0.08f, 2.3f, 0.5f), new Vector3(-2.32f, 1.55f, z), _steel, t);
            Box("RibR" + i, new Vector3(0.08f, 2.3f, 0.5f), new Vector3(2.32f, 1.55f, z), _steel, t);
        }
        Box("Vent1", new Vector3(1.5f, 0.5f, 0.08f), new Vector3(-0.9f, 2.2f, 1.72f), _dark, t);
        Box("Vent2", new Vector3(1.5f, 0.5f, 0.08f), new Vector3(0.9f, 2.2f, 1.72f), _dark, t);
        Box("NamePlate", new Vector3(1.4f, 0.34f, 0.06f), new Vector3(-1.2f, 2.85f, -1.72f), _accent, t);

        Box("ControlPanel", new Vector3(0.95f, 1.3f, 0.35f), new Vector3(1.75f, 1.75f, -1.6f), _dark, t);
        Box("Screen", new Vector3(0.65f, 0.5f, 0.06f), new Vector3(1.75f, 2.0f, -1.8f), _screen, t);
        Cyl("Btn1", 0.09f, 0.06f, new Vector3(1.5f, 1.45f, -1.8f), _green, t, Quaternion.Euler(90, 0, 0));
        Cyl("Btn2", 0.09f, 0.06f, new Vector3(1.75f, 1.45f, -1.8f), _accent, t, Quaternion.Euler(90, 0, 0));
        Cyl("Btn3", 0.09f, 0.06f, new Vector3(2.0f, 1.45f, -1.8f), _red, t, Quaternion.Euler(90, 0, 0));

        // Сигнальная башня: красный / жёлтый / зелёный
        Cyl("LightPole", 0.07f, 0.3f, new Vector3(1.8f, 3.55f, -1.0f), _dark, t);
        Cyl("LampRed", 0.22f, 0.2f, new Vector3(1.8f, 3.78f, -1.0f), _red, t);
        Cyl("LampYellow", 0.22f, 0.2f, new Vector3(1.8f, 4.0f, -1.0f), _accent, t);
        GameObject lamp = Cyl("StatusLight", 0.22f, 0.2f, new Vector3(1.8f, 4.22f, -1.0f), _green, t);

        GameObject spindleGo = Cyl("Spindle", 0.55f, 0.7f, new Vector3(0, 1.3f, 0.6f), _steel, t);

        CncMachine m = root.AddComponent<CncMachine>();
        m.door = pivot;
        m.spindle = spindleGo.transform;
        m.statusLight = lamp.GetComponent<MeshRenderer>();
        return m;
    }

    static RobotArm BuildArm(string name, Vector3 worldPos)
    {
        float l1 = 1.45f, l2 = 1.15f;
        GameObject root = new GameObject(name);
        root.transform.position = worldPos;

        Cyl("Base", 0.8f, 0.25f, new Vector3(0, 0.125f, 0), _steel, root.transform);
        Cyl("Column", 0.45f, 0.5f, new Vector3(0, 0.5f, 0), _machine, root.transform);

        Transform yaw = Empty("YawJoint", new Vector3(0, 0.75f, 0), root.transform).transform;
        Box("ShoulderBlock", new Vector3(0.42f, 0.34f, 0.42f), new Vector3(0, 0.16f, 0), _machine, yaw);

        Transform shoulder = Empty("ShoulderJoint", new Vector3(0, 0.33f, 0), yaw).transform;
        // Звено тянется вдоль локального +X: куб масштабируется по Y и доворачивается на -90° по Z
        Box("UpperArm", new Vector3(0.22f, l1, 0.22f), new Vector3(l1 / 2, 0, 0), _accent, shoulder, Quaternion.Euler(0, 0, -90));

        Transform elbow = Empty("ElbowJoint", new Vector3(l1, 0, 0), shoulder).transform;
        Box("ForeArm", new Vector3(0.18f, l2, 0.18f), new Vector3(l2 / 2, 0, 0), _accent, elbow, Quaternion.Euler(0, 0, -90));

        Transform wrist = Empty("WristJoint", new Vector3(l2, 0, 0), elbow).transform;
        // Захват рассчитан на цилиндр Ø0.5: пальцы по краям детали, в раскрытом виде
        // зазор больше диаметра, в закрытом — прижимаются к боковой поверхности.
        Box("Palm", new Vector3(0.26f, 0.12f, 0.62f), new Vector3(0f, 0.34f, 0f), _dark, wrist);
        Transform fL = Box("FingerLeft", new Vector3(0.07f, 0.34f, 0.07f), new Vector3(0f, 0.16f, 0.29f), _steel, wrist).transform;
        Transform fR = Box("FingerRight", new Vector3(0.07f, 0.34f, 0.07f), new Vector3(0f, 0.16f, -0.29f), _steel, wrist).transform;

        RobotArm arm = root.AddComponent<RobotArm>();
        arm.yawJoint = yaw;
        arm.shoulderJoint = shoulder;
        arm.elbowJoint = elbow;
        arm.wristJoint = wrist;
        arm.fingerLeft = fL;
        arm.fingerRight = fR;
        arm.length1 = l1;
        arm.length2 = l2;
        return arm;
    }

    static ConveyorBelt BuildConveyor(string name, Vector3 worldPos)
    {
        GameObject root = new GameObject(name);
        root.transform.position = worldPos;
        Transform t = root.transform;

        Box("Frame", new Vector3(9.5f, 0.3f, 1.3f), Vector3.zero, _steel, t);
        Box("Belt", new Vector3(9.3f, 0.06f, 1.1f), new Vector3(0, 0.18f, 0), _beltMat, t);
        Box("RailL", new Vector3(9.5f, 0.22f, 0.1f), new Vector3(0, 0.22f, 0.68f), _accent, t);
        Box("RailR", new Vector3(9.5f, 0.22f, 0.1f), new Vector3(0, 0.22f, -0.68f), _accent, t);

        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0) ? -4.3f : 4.3f;
            float z = (i < 2) ? 0.55f : -0.55f;
            Box("Leg" + i, new Vector3(0.14f, 0.45f, 0.14f), new Vector3(x, -0.225f, z), _dark, t);
        }

        Transform[] rollers = new Transform[8];
        for (int i = 0; i < 8; i++)
        {
            float x = -4.2f + i * 1.2f;
            rollers[i] = Cyl("Roller" + i, 0.12f, 1.05f, new Vector3(x, 0.18f, 0), _steel, t, Quaternion.Euler(90, 0, 0)).transform;
        }

        Box("Stopper", new Vector3(0.12f, 0.35f, 1.0f), new Vector3(4.7f, 0.28f, 0), _accent, t);

        ConveyorBelt belt = root.AddComponent<ConveyorBelt>();
        belt.speed = 1.1f;
        belt.endLocalX = 4.55f;
        belt.rollers = rollers;
        return belt;
    }

    static ShelfRack BuildDecor()
    {
        // Стеллаж-накопитель (внешний ассет): сюда тележка привозит готовые цилиндры.
        // Если OBJ не импортируется — fallback на FBX (Quaternius, CC0).
        GameObject rackGo = PlaceModel("Assets/Models/WarehouseShelving.obj", new Vector3(-8f, 0, 11.6f), 2.8f, 0f)
                         ?? PlaceModel("Assets/Models/ShelfTall.fbx", new Vector3(-8f, 0, 11.6f), 2.2f, 0f);
        ShelfRack rack = null;
        if (rackGo != null)
        {
            rack = rackGo.AddComponent<ShelfRack>();
            Bounds rb = GetBounds(rackGo);
            for (int lv = 0; lv < 3; lv++)
                for (int c = 0; c < 3; c++)
                {
                    Vector3 wp = new Vector3(
                        rb.center.x + (c - 1) * 0.8f,
                        rb.min.y + rb.size.y * (0.26f + 0.25f * lv),
                        rb.center.z);
                    Transform s = new GameObject("RackSlot" + lv + "_" + c).transform;
                    s.SetParent(rackGo.transform, false);
                    s.localPosition = rackGo.transform.InverseTransformPoint(wp);
                    rack.slots.Add(s);
                }
        }
        else
        {
            Debug.LogError("[WorkshopBuilder] Модель стеллажа-накопителя не найдена.");
        }

        // Декоративный стеллаж
        BuildShelf("Shelf2", new Vector3(8f, 0, 11.6f));

        // Верстак (сверлильный станок) — «прилегающее оборудование» цеха
        GameObject drill = new GameObject("DrillPress");
        drill.transform.position = new Vector3(-7f, 0, 9);
        Box("Base", new Vector3(1.0f, 0.2f, 0.8f), new Vector3(0, 0.1f, 0), _dark, drill.transform);
        Cyl("Column", 0.3f, 2.6f, new Vector3(0, 1.5f, 0), _steel, drill.transform);
        Box("Table", new Vector3(1.2f, 0.15f, 1.0f), new Vector3(0, 0.95f, 0.35f), _dark, drill.transform);
        Box("Head", new Vector3(0.7f, 0.6f, 0.95f), new Vector3(0, 2.35f, 0.2f), _machine, drill.transform);

        // Ящики с заготовками у стены
        Box("Bin1", new Vector3(0.8f, 0.5f, 0.8f), new Vector3(-3.5f, 0.25f, 11.3f), _part);
        Box("Bin2", new Vector3(0.8f, 0.5f, 0.8f), new Vector3(-2.3f, 0.25f, 11.5f), _cart);
        Box("Bin3", new Vector3(0.8f, 0.5f, 0.8f), new Vector3(-3.0f, 0.25f, 12.3f), _accent);

        return rack;
    }

    static void BuildShelf(string name, Vector3 pos)
    {
        GameObject root = new GameObject(name);
        root.transform.position = pos;
        Transform t = root.transform;

        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0) ? -1.4f : 1.4f;
            float z = (i < 2) ? 0.45f : -0.45f;
            Box("Post" + i, new Vector3(0.12f, 3.0f, 0.12f), new Vector3(x, 1.5f, z), _steel, t);
        }
        float[] levels = { 0.6f, 1.6f, 2.6f };
        for (int i = 0; i < 3; i++)
            Box("Shelf" + i, new Vector3(3.0f, 0.09f, 1.05f), new Vector3(0, levels[i], 0), _wood, t);

        Box("BoxOnShelf1", new Vector3(0.55f, 0.45f, 0.55f), new Vector3(-0.9f, 0.87f, 0), _part, t);
        Box("BoxOnShelf2", new Vector3(0.55f, 0.45f, 0.55f), new Vector3(0.2f, 1.87f, 0.1f), _accent, t);
        Box("BoxOnShelf3", new Vector3(0.55f, 0.45f, 0.55f), new Vector3(0.9f, 0.87f, -0.15f), _cart, t);
    }
}
#endif