using UnityEngine;

// A gallery pose, independent of simulation time and transport orders.
public sealed class TinkerHoist : MonoBehaviour
{
    public Transform wheel, line, hook;
    public const float Rest = .48f;
    public const float Stroke = .76f;
    public const float Radius = .091f;

    public void Pose(float fraction)
    {
        float rise = Mathf.Clamp01(fraction) * Stroke;
        wheel.localRotation = Quaternion.AngleAxis(-rise / Radius * Mathf.Rad2Deg, Vector3.right);
        var exit = line.localPosition;
        hook.localPosition = new Vector3(exit.x, Rest + rise, exit.z);
        line.localScale = new Vector3(1, exit.y - hook.localPosition.y, 1);
    }
}
