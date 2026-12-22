using System;
using Grimbel.Map;
using UnityEngine;

// Standalone visual gallery. It never advances the mission or alters its rules.
[RequireComponent(typeof(GapView))]
public sealed class FortificationGallery : MonoBehaviour
{
    public GameObject kit;
    private GapView board;
    private Camera eye;
    private int quarter;
    private bool visible = true;
    private bool roofVisible;
    private bool focus;

    private void Start()
    {
        Open();
#if GTD_FORTIFICATION_CHECK
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-checkFortification") >= 0)
        {
            enabled = false;
            StartCoroutine(Profile());
        }
#endif
    }

#if GTD_FORTIFICATION_CHECK
    private System.Collections.IEnumerator Profile()
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        using var calls = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
        using var triangles = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
        var end = new WaitForEndOfFrame();
        var before = JsonUtility.ToJson(board.Mission.Game.Capture());
        Debug.Log($"B3 player {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}");
        foreach (bool show in new[] { false, true, true, false })
        {
            Show(show, 0);
            for (int i = 0; i < 45; i++) yield return end;
            var rows = new string[120];
            double previous = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < rows.Length; i++)
            {
                yield return end;
                double now = Time.realtimeSinceStartupAsDouble;
                rows[i] = FormattableString.Invariant($"{(now-previous)*1000:F4},{calls.LastValue},{triangles.LastValue}");
                previous = now;
            }
            Debug.Log($"B3 player samples {show} " + string.Join("|", rows));
        }
        if (before != JsonUtility.ToJson(board.Mission.Game.Capture()))
        {
            Debug.LogError("Gallery changed mission state");
            Application.Quit(1);
            yield break;
        }
        Debug.Log("Fortification player passed");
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
        foreach (var item in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (item.name == "Boulder" && !item.IsChildOf(kit.transform)) item.gameObject.SetActive(false);
        for (int z = 3; z <= 6; z++)
            for (int x = 2; x <= 10; x++)
                board.Mission.Plants.Reserve(Grimbel.Simulation.LastGap.Cell(x, z));
        Show(true, 0);
    }

    public void Show(bool show, int turn)
    {
        visible = show;
        quarter = ((turn % 4) + 4) % 4;
        kit.SetActive(show);
        foreach (var transform in kit.GetComponentsInChildren<Transform>(true))
            if (transform.name.StartsWith("B3TowerRoof", StringComparison.Ordinal))
                transform.gameObject.SetActive(roofVisible);
        board.Mission.FrameLook(204 + 90 * quarter, 1);
        if (focus)
        {
            eye.orthographicSize = Mathf.Max(4.2f, 5f / eye.aspect);
            eye.transform.rotation = Quaternion.Euler(35, 204 + 90 * quarter, 0);
            eye.transform.position = new Vector3(6, 2.4f, 4.7f) - eye.transform.forward * 24;
        }
    }

    public void SetRoof(bool show)
    {
        roofVisible = show;
        Show(visible, quarter);
    }

    public void SetFocus(bool value)
    {
        focus = value;
        Show(visible, quarter);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Q)) Show(visible, quarter - 1);
        if (Input.GetKeyDown(KeyCode.E)) Show(visible, quarter + 1);
        if (Input.GetKeyDown(KeyCode.Space)) Show(!visible, quarter);
        if (Input.GetKeyDown(KeyCode.R)) SetRoof(!roofVisible);
        if (Input.GetKeyDown(KeyCode.Tab)) SetFocus(!focus);
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(12, 12, 650, 28), "Befestigung · Q/E drehen · R Dach · Tab Nahsicht · Leertaste Vergleich");
    }

}
