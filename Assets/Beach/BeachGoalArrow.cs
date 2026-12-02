using UnityEngine;

/// <summary>A non-colliding floating marker above the treasure destination.</summary>
public class BeachGoalArrow : MonoBehaviour
{
    public Transform hole;
    void Update()
    {
        if (!hole) return;
        transform.position = hole.position + Vector3.up * (0.42f + 0.025f * Mathf.Sin(Time.time * 2));
        transform.rotation = Quaternion.Euler(0, Time.time * 30, 0);
    }
}
