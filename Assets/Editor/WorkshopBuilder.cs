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
                   _cart, _steel, _dark, _green, _screen, _wood;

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
        _part    = MakeMat("MatPart",    new Color(0.72f, 0.52f, 0.22f));
        _cart    = MakeMat("MatCart",    new Color(0.18f, 0.44f, 0.78f));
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

        // --- Тележка (AGV) и маршрут ---
        GameObject route = new GameObject("Route");
        Vector3[] wpPos =
        {
            new Vector3(-12f, 0, -5f),
            new Vector3(12f, 0, -5f),
            new Vector3(12.6f, 0, 2.6f),   // станция погрузки (у конца выходного конвейера)
            new Vector3(-12.6f, 0, 2.6f),
        };
        Transform[] wps = new Transform[4];
        for (int i = 0; i < 4; i++)
            wps[i] = Empty("WP" + i, wpPos[i], route.transform).transform;

        GameObject cartGo = new GameObject("Cart");
        cartGo.transform.position = wpPos[0];
        Box("Chassis", new Vector3(1.5f, 0.3f, 0.9f), new Vector3(0, 0.35f, 0), _dark, cartGo.transform);
        Box("Platform", new Vector3(1.7f, 0.22f, 1.1f), new Vector3(0, 0.58f, 0), _cart, cartGo.transform);
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0) ? -0.6f : 0.6f;
            float z = (i < 2) ? 0.55f : -0.55f;
            Cyl("Wheel" + i, 0.5f, 0.16f, new Vector3(x, 0.25f, z), _dark, cartGo.transform, Quaternion.Euler(90, 0, 0));
        }
        Cyl("Beacon", 0.14f, 0.2f, new Vector3(0.65f, 0.82f, 0), _accent, cartGo.transform);
        Transform slot = Empty("CartSlot", new Vector3(0, 0.89f, 0), cartGo.transform).transform;

        CartMover cart = cartGo.AddComponent<CartMover>();
        cart.waypoints = wps;
        cart.speed = 2.2f;
        cart.dwellTime = 2.5f;

        BuildDecor();

        // --- Префаб детали ---
        GameObject partGo = Cyl("Part", 0.5f, 0.4f, new Vector3(0, 0.2f, 0), _part, null);
        PrefabUtility.SaveAsPrefabAsset(partGo, PrefabPath);
        Object.DestroyImmediate(partGo);

        // --- Оркестратор ячейки ---
        GameObject ctrlGo = new GameObject("WorkshopController");
        WorkshopController ctrl = ctrlGo.AddComponent<WorkshopController>();
        ctrl.machine = machine;
        ctrl.armIn = armIn;
        ctrl.armOut = armOut;
        ctrl.infeed = infeed;
        ctrl.outfeed = outfeed;
        ctrl.cart = cart;
        ctrl.cartSlot = slot;
        ctrl.partPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        ctrl.spawnLocal = new Vector3(-4.3f, 0.44f, 0f);
        ctrl.pickPos = infeed.transform.position + new Vector3(infeed.endLocalX, 0.44f, 0f);
        ctrl.machineInPos = new Vector3(0f, 1.2f, 5.0f);
        ctrl.placeOutPos = outfeed.transform.position + new Vector3(-4.4f, 0.44f, 0f);
        ctrl.loadStationIndex = 2;

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
        Debug.Log("[WorkshopBuilder] Сцена цеха собрана: " + ScenePath);
    }

    // ---------------- Помощники ----------------

    static void EnsureFolder(string parent, string name)
    {
        string path = parent + "/" + name;
        if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, name);
    }

    static Material MakeMat(string name, Color color)
    {
        string path = "Assets/Materials/" + name + ".mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader shader = Shader.Find("Standard")
                     ?? Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Diffuse");
        if (shader == null)
        {
            Debug.LogError("[WorkshopBuilder] Не найден подходящий шейдер (Standard/URP Lit/Diffuse).");
            return null;
        }

        Material mat = new Material(shader);
        mat.color = color;
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.4f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.05f);
        AssetDatabase.CreateAsset(mat, path);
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
            cam.transform.position = new Vector3(17, 12, -16);
            cam.transform.LookAt(new Vector3(0, 1, 2));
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

    static CncMachine BuildMachine()
    {
        GameObject root = new GameObject("CNC-001");
        root.transform.position = new Vector3(0, 0, 6);
        Transform t = root.transform;

        Box("Body", new Vector3(4.6f, 3.2f, 3.4f), new Vector3(0, 1.6f, 0), _machine, t);
        Box("TopStripe", new Vector3(4.62f, 0.24f, 3.42f), new Vector3(0, 3.32f, 0), _accent, t);
        Box("DoorFrame", new Vector3(2.7f, 2.5f, 0.16f), new Vector3(0, 1.35f, -1.78f), _light, t);

        // Распашная дверь: pivot у левого края, дверца смещена вправо от петли
        Transform pivot = Empty("DoorPivot", new Vector3(-1.15f, 1.35f, -1.70f), t).transform;
        GameObject door = Box("Door", new Vector3(2.3f, 2.1f, 0.12f), new Vector3(1.15f, 0, 0), _light, pivot);
        Box("DoorWindow", new Vector3(1.3f, 1.1f, 0.06f), new Vector3(0, 0.15f, -0.07f), _dark, door.transform);

        Box("ControlPanel", new Vector3(0.95f, 1.3f, 0.35f), new Vector3(1.75f, 1.75f, -1.6f), _dark, t);
        Box("Screen", new Vector3(0.65f, 0.5f, 0.06f), new Vector3(1.75f, 2.0f, -1.8f), _screen, t);

        Cyl("LightPole", 0.07f, 0.35f, new Vector3(1.8f, 3.45f, -1.0f), _dark, t);
        GameObject lamp = Cyl("StatusLight", 0.22f, 0.3f, new Vector3(1.8f, 3.75f, -1.0f), _green, t);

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
        Box("Palm", new Vector3(0.3f, 0.14f, 0.36f), new Vector3(0.12f, 0, 0), _dark, wrist);
        Transform fL = Box("FingerLeft", new Vector3(0.07f, 0.3f, 0.07f), new Vector3(0.24f, -0.12f, 0.15f), _steel, wrist).transform;
        Transform fR = Box("FingerRight", new Vector3(0.07f, 0.3f, 0.07f), new Vector3(0.24f, -0.12f, -0.15f), _steel, wrist).transform;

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

    static void BuildDecor()
    {
        // Стеллажи
        BuildShelf("Shelf1", new Vector3(-8f, 0, 11.6f));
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