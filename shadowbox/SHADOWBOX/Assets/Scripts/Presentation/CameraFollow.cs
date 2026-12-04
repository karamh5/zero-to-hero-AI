using UnityEngine;

// Put this on the Main Camera. It sits behind and slightly to the right of your boxer and follows as he moves and turns.
// ShowBuilder temporarily takes the camera over during the corner talk (useOverride).
public class CameraFollow : MonoBehaviour
{
    public Transform target;       // your boxer (Fighter_A)
    public Transform opponent;     // the other boxer (Fighter_B)
    public float back = 2.4f;      // distance behind your boxer
    public float height = 1.9f;    // camera height
    public float side = 0.5f;      // shift to the right so your boxer is not hiding the opponent
    public float lookHeight = 1.35f;
    [Range(0f, 1f)] public float lookAtOpponent = 0.75f;   // 0 = look at your own boxer, 1 = look at the opponent
    public float smooth = 8f;      // higher = snappier camera

    [HideInInspector] public bool useOverride;
    [HideInInspector] public Vector3 overridePos, overrideLook;

    void LateUpdate()
    {
        if (target == null || opponent == null) return;
        float k = 1f - Mathf.Exp(-smooth * Time.unscaledDeltaTime);
        if (useOverride)
        {
            float ko = 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
            transform.position = Vector3.Lerp(transform.position, overridePos, ko);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(overrideLook - transform.position), ko);
            return;
        }
        Vector3 dir = opponent.position - target.position; dir.y = 0f;
        dir = dir.sqrMagnitude < 1e-4f ? target.forward : dir.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        Vector3 wantPos = target.position - dir * back + right * side + Vector3.up * height;
        Vector3 focus = Vector3.Lerp(target.position, opponent.position, lookAtOpponent) + Vector3.up * lookHeight;
        transform.position = Vector3.Lerp(transform.position, wantPos, k);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(focus - transform.position), k);
    }
}
