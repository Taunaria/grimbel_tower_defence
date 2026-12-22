using Grimbel.Map;
using UnityEngine;

public sealed class SquareGallery : MonoBehaviour
{
    public Transform square;
    public GrimbelActor worker;
    public GrimbelActor carrier;
    public Transform hand, stirrer;
    float angle = 35;
    bool detail;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Tab)) detail = !detail;
        angle += (Input.GetKey(KeyCode.E) ? 1 : Input.GetKey(KeyCode.Q) ? -1 : 0) * Time.deltaTime * 65;
        Pose(Mathf.Repeat(Time.time * .4f, 1));
        Frame(GetComponent<Camera>());
    }

    public void Pose(float phase)
    {
        worker.Sample(GrimbelActor.Action.Hammer, phase);
        if (worker.hammer) worker.hammer.SetActive(false);
        carrier.Sample(GrimbelActor.Action.Walk, phase);
        var tip = square.TransformPoint(new Vector3(.10f * Mathf.Cos(phase * Mathf.PI * 2), .86f,
            .10f * Mathf.Sin(phase * Mathf.PI * 2)));
        var delta = hand.position - tip;
        stirrer.position = tip;
        stirrer.rotation = Quaternion.FromToRotation(Vector3.up, delta);
        stirrer.localScale = new Vector3(1, delta.magnitude / (2f / 2.4f), 1);
    }

    public void Frame(Camera camera)
    {
        camera.orthographic = true;
        camera.orthographicSize = detail ? 1.1f : 2.8f;
        camera.transform.rotation = Quaternion.Euler(35, angle, 0);
        camera.transform.position = square.position + Vector3.up * .7f - camera.transform.forward * 24;
    }

    void OnGUI()
    {
        GUI.Box(new Rect(12, 10, 300, 30), "Kesselplatz  ·  Q/E drehen  ·  Tab Detail");
    }
}
