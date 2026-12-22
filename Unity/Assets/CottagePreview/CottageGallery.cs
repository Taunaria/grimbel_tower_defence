using Grimbel.Map;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

// Only used by the standalone comparison scene. The disabled GapView still
// builds the real board and camera, but never reads input or advances a tick.
[RequireComponent(typeof(GapView))]
public sealed class CottageGallery : MonoBehaviour
{
    public GameObject[] houses;
    public static readonly Vector3 PlotCenter = new(8, 1.5f, 5);
    int stage = 1, quarter;
    bool close, grid, focus = true, annex = true;
    GapView board;
    Camera eye;
    Canvas hud;

    void Start()
    {
        Open();
#if GTD_COTTAGE_CHECK
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-checkCottage") >= 0)
        {
            enabled = false;
            StartCoroutine(Profile());
        }
#endif
    }

#if GTD_COTTAGE_CHECK
    System.Collections.IEnumerator Profile()
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        string path = System.IO.Path.GetDirectoryName(Application.consoleLogPath);
        using var calls = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
        using var tris = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
        var end = new WaitForEndOfFrame();
        Debug.Log($"B1 player {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}");
        string state = JsonUtility.ToJson(board.Mission.Game.Capture());
        foreach (int level in new[] {0, 3, 3, 0})
        {
            Show(level, 0, false, false, false, true);
            for (int i=0; i<45; i++) yield return end;
            var rows = new string[120];
            double previous = Time.realtimeSinceStartupAsDouble;
            for (int i=0; i<rows.Length; i++)
            {
                yield return end;
                double now = Time.realtimeSinceStartupAsDouble;
                rows[i] = System.FormattableString.Invariant($"{(now-previous)*1000:F4},{calls.LastValue},{tris.LastValue}");
                previous = now;
            }
            Debug.Log($"B1 player samples {level} " + string.Join("|", rows));
        }
        foreach (int level in new[] {0,1,2,3})
        {
            Show(level, 0, true, true, true, true);
            for (int i=0; i<8; i++) yield return end;
            var image = new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);
            image.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(path, $"Grid-{Screen.height}-{level}.jpg"), image.EncodeToJPG(90));
            Destroy(image);
        }
        if (board.Mission.Game.Step!=0 || state!=JsonUtility.ToJson(board.Mission.Game.Capture()))
        {
            Debug.LogError("Gallery changed mission state");
            Application.Quit(1);
            yield break;
        }
        Debug.Log("Cottage player passed");
        Application.Quit(0);
    }
#endif

    public void Open()
    {
        if (board) return;
        eye = GetComponent<Camera>();
        board = GetComponent<GapView>();
        board.Open();
        board.StartMission();
        hud = System.Array.Find(FindObjectsByType<Canvas>(FindObjectsSortMode.None),
            c => c.worldCamera == eye && c.isRootCanvas);
        Show(stage, quarter, close, grid, focus, annex);
    }

    public void Show(int level, int turn, bool zoom, bool lines, bool detail, bool includeAnnex)
    {
        stage = level;
        quarter = turn;
        close = zoom;
        grid = lines;
        focus = detail;
        annex = includeAnnex;
        for (int i = 0; i < houses.Length; i++)
        {
            houses[i].SetActive(level == i + 1);
            if (i > 0) houses[i].transform.Find("Side/Woodstore").gameObject.SetActive(annex);
        }

        // Keep the entire plot empty of vegetation even for the before image.
        var view = board.Mission;
        for (int z = 4; z <= 5; z++)
            for (int x = 7; x <= 9; x++)
                view.Plants.Reserve(Cell(x, z));
        board.ShowGrid(grid);
        float angle = 204 + 90 * turn;
        float scale = close ? .65f : 1;
        view.FrameLook(angle, scale);
        if (hud) hud.enabled = !focus;
        if (!focus) return;

        // Extra gallery lens. Center the full expansion envelope, never the
        // bounds of the active model (the empty site must have the same pose).
        eye.orthographicSize = Mathf.Max(3.55f, 3.8f / eye.aspect) * scale;
        transform.rotation = Quaternion.Euler(35, angle, 0);
        transform.position = PlotCenter + new Vector3(.38f, 1.36f, 0) - transform.forward * 24;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Space)) stage = (stage + 1) % 4;
        else if (Input.GetKeyDown(KeyCode.Q)) quarter = (quarter + 3) % 4;
        else if (Input.GetKeyDown(KeyCode.E)) quarter = (quarter + 1) % 4;
        else if (Input.GetKeyDown(KeyCode.Tab)) focus = !focus;
        else if (Input.GetKeyDown(KeyCode.G)) grid = !grid;
        else if (Input.GetKeyDown(KeyCode.A)) annex = !annex;
        else if (Input.GetKeyDown(KeyCode.Z)) close = !close;
        else return;
        Show(stage, quarter, close, grid, focus, annex);
    }
}
