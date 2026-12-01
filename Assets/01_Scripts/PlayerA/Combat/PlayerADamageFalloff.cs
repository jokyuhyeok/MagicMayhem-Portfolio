using UnityEngine;

// Applies the shared integer damage curve to an attack's impact point and target center.
public static class PlayerADamageFalloff
{
    private const float CenterMultiplier = 1.2f;
    private const float EdgeMultiplier = 0.8f;
    private const float DistanceExponent = 0.75f;
    private const float MinimumRange = 0.01f;

    public static float Apply(float damage, Vector3 impactPoint, IDamageable target, float radius, out float quality)
    {
        if (target is not Component targetComponent)
        {
            quality = 0.5f;
            return Mathf.Round(damage);
        }

        float falloffRange = Mathf.Max(0f, radius);
        Vector3 targetCenter = targetComponent.transform.position;
        Collider targetCollider = targetComponent.GetComponentInChildren<Collider>();

        if (targetCollider != null)
        {
            Bounds bounds = targetCollider.bounds;
            targetCenter = bounds.center;
            falloffRange += bounds.extents.magnitude;
        }

        falloffRange = Mathf.Max(MinimumRange, falloffRange);
        float normalizedDistance = Mathf.Clamp01(Vector3.Distance(impactPoint, targetCenter) / falloffRange);
        float distanceCurve = Mathf.Pow(normalizedDistance, DistanceExponent);
        quality = 1f - distanceCurve;
        float multiplier = Mathf.Lerp(CenterMultiplier, EdgeMultiplier, distanceCurve);

        return Mathf.Round(damage * multiplier);
    }
}
