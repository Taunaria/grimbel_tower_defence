using Grimbel.Map;
using UnityEngine;

[RequireComponent(typeof(GapView))]
public sealed class TinkerGallery : MonoBehaviour
{
    public GameObject shop, bank, canopy;
    public TinkerHoist crane;
    GapView board;
    Canvas hud;
    bool paused, mission;
    int quarter;
    float phase, originalNear;

    void Start()
    {
        Open();
#if GTD_TINKER_CHECK
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-checkTinker")>=0)
            StartCoroutine(Profile());
#endif
    }

#if GTD_TINKER_CHECK
    System.Collections.IEnumerator Profile()
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        var game = board.Mission.Game;
        string state = JsonUtility.ToJson(game.Capture());
        Frame(0,true);
        using var calls = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Draw Calls Count");
        using var tris = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Triangles Count");
        var end = new WaitForEndOfFrame();
        Debug.Log($"B2 player {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}");
        foreach (var mode in new[]{"empty","still","moving","moving","still","empty"})
        {
            shop.SetActive(mode!="empty");
            paused = mode!="moving";
            phase = 0;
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
            Debug.Log($"B2 samples {mode} "+string.Join("|",rows));
        }
        bool ok = game.Step==0 && state==JsonUtility.ToJson(game.Capture());
        Debug.Log($"B2 player unchanged={ok}");
        Application.Quit(ok ? 0 : 1);
    }
#endif

    public void Open()
    {
        if (board) return;
        board = GetComponent<GapView>();
        originalNear = GetComponent<Camera>().nearClipPlane;
        board.Open();
        board.StartMission();
        hud = System.Array.Find(FindObjectsByType<Canvas>(FindObjectsSortMode.None),
            c => c.worldCamera == GetComponent<Camera>() && c.isRootCanvas);
        for (int x = 7; x <= 9; x++)
            for (int z = 4; z <= 5; z++)
                board.Mission.Plants.Reserve(Grimbel.Simulation.LastGap.Cell(x,z));
        Frame(0,false);
        crane.Pose(0);
    }

    public void Frame(int turn, bool gameplay)
    {
        quarter = turn;
        mission = gameplay;
        float angle = 156 + 90 * turn;
        board.Mission.FrameLook(angle,1);
        if (hud) hud.enabled = mission;
        var eye = GetComponent<Camera>();
        eye.nearClipPlane = mission ? originalNear : 21.75f;
        // Keep the board, but keep the nearby watchtower out of the close-ups.
        foreach (var model in board.Mission.Models.Silhouettes.Values)
            foreach (var part in model) part.forceRenderingOff = !mission;
        if (mission) return;
        eye.orthographicSize = Mathf.Max(1.86f, 2.2f / eye.aspect);
        transform.rotation = Quaternion.Euler(23,angle,0);
        transform.position = shop.transform.position + Vector3.up * 1.04f - transform.forward * 24;
    }

    public void Sample(float seconds)
    {
        // One second resting on the ground, two up, one held, two down.
        float t = Mathf.Repeat(seconds,6);
        crane.Pose(Mathf.SmoothStep(0,1, (t < 4 ? t-1 : 6-t) * .5f));
    }

    static void Toggle(GameObject obj) => obj.SetActive(!obj.activeSelf);

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Q)) Frame((quarter+3)%4,mission);
        if (Input.GetKeyDown(KeyCode.E)) Frame((quarter+1)%4,mission);
        if (Input.GetKeyDown(KeyCode.Tab)) Frame(quarter,!mission);
        if (Input.GetKeyDown(KeyCode.B)) Toggle(bank);
        if (Input.GetKeyDown(KeyCode.C)) Toggle(crane.gameObject);
        if (Input.GetKeyDown(KeyCode.V)) Toggle(canopy);
        if (Input.GetKeyDown(KeyCode.Space)) paused = !paused;
        if (!paused) phase = Mathf.Repeat(phase + Time.unscaledDeltaTime,6);
        Sample(phase);
    }
}
