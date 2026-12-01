using System;
using UnityEngine;

// "조각의 몇 % 지점에서 이펙트를 한 번 낼지" 한 줄 (칼을 휘두르는 순간의 불꽃 베기 등)
// 조각의 Effects에 둔다. 일반 공격과 스킬이 똑같이 쓴다 (재생은 PlayerBPiecePlayer)
//
// 위치·회전은 B 기준이다. B 위치는 몸 가운데(발에서 약 1m 위)라서 Offset (0, -1, 1) = 발 높이, 앞으로 1m
// AtSwordTip을 켜면 이펙트가 나는 순간의 칼끝에서 낸다 (칼이 빠르게 움직이는 모션은 고정 위치가 맞지 않는다)
// 이펙트는 생긴 자리에 남는다 (B를 따라가지 않는다)
// 시점은 클립 전체 길이 기준 0~1. 조각의 ClipStart 이하면 조각이 시작되자마자 낸다
[Serializable]
public class PlayerBEffectCue
{
    private const float GroundCheckUp = 2f;        // 바닥 찾기를 이만큼 위에서 시작한다
    private const float GroundCheckDistance = 12f; // 아래로 이만큼까지 찾는다
    private const float GroundLift = 0.02f;        // 바닥과 겹쳐 깜빡이지 않게 살짝 띄운다
    private static readonly RaycastHit[] s_groundHits = new RaycastHit[8];

    [Tooltip("낼 시점 (클립 전체 길이 기준 0~1). 보통 판정 구간 Start와 같게")]
    [Range(0f, 1f)] public float At = 0f;

    [Tooltip("이펙트 프리팹 (파티클). 반복 재생으로 만들어진 것도 한 번만 재생하고 사라진다")]
    public GameObject Prefab;

    [Tooltip("켜면 바닥에 붙인다 (B가 공중에 있어도 그 아래 바닥 높이로). 땅 흔적·구덩이 이펙트")]
    public bool OnGround = false;

    [Tooltip("켜면 이펙트가 나는 순간의 칼끝에서 낸다 (Offset은 칼끝에서 더 옮길 양). 끄면 B 몸 기준 Offset 자리")]
    public bool AtSwordTip = false;

    [Tooltip("B 위치(몸 가운데) 기준 위치(m). x = 오른쪽, y = 위, z = 앞. 땅에 내려면 y = -1. AtSwordTip이면 칼끝에서 옮길 양")]
    public Vector3 Offset = new Vector3(0f, 0f, 0.6f);

    [Tooltip("B 몸 기준 회전(도). 베기 방향에 맞게 돌린다 (z = 앞을 축으로 기울이기)")]
    public Vector3 Rotation = Vector3.zero;

    [Tooltip("크기 배율. 1 = 프리팹 그대로")]
    [Min(0.01f)] public float Scale = 1f;

    [Tooltip("이 시간(초)이 지나면 지운다")]
    [Min(0.1f)] public float Lifetime = 1.5f;

    // B 몸 기준 위치·회전으로 이펙트를 낸다. AtSwordTip이면 hitbox의 칼끝에서 (hitbox가 없으면 B 몸 기준)
    public void Spawn(Transform body, PlayerBSwordHitbox hitbox)
    {
        Vector3 position = body.TransformPoint(Offset);

        if (AtSwordTip && hitbox != null) position = hitbox.BladeTip + body.TransformDirection(Offset);
        if (OnGround) position = SnapToGround(position, body);

        Quaternion rotation = body.rotation * Quaternion.Euler(Rotation);
        SpawnOnce(Prefab, position, rotation, Scale, Lifetime);
    }

    // position 바로 아래 바닥 높이로 내린다 (body 몸과 적은 건너뛴다). 바닥을 못 찾으면 그대로
    public static Vector3 SnapToGround(Vector3 position, Transform body)
    {
        int count = Physics.RaycastNonAlloc(position + Vector3.up * GroundCheckUp, Vector3.down, s_groundHits, GroundCheckDistance, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider other = s_groundHits[i].collider;

            if ((body != null && other.transform.IsChildOf(body)) || other.GetComponentInParent<IDamageable>() != null) continue;
            if (s_groundHits[i].distance >= nearest) continue;

            nearest = s_groundHits[i].distance;
            position.y = s_groundHits[i].point.y + GroundLift;
        }

        return position;
    }

    // 이펙트를 만들고, 반복 재생을 꺼서 한 번만 재생하게 한 뒤 lifetime초 뒤에 지운다
    // (에셋 프리팹은 데모용으로 반복 재생인 것이 많다. 프리팹 원본은 건드리지 않고 만든 것만 바꾼다)
    public static void SpawnOnce(GameObject prefab, Vector3 position, Quaternion rotation, float scale, float lifetime)
    {
        SpawnOnce(prefab, position, rotation, new Vector3(scale, scale, scale), lifetime);
    }

    // 축마다 다른 크기 배율로 (길 따라 늘이는 띠 이펙트)
    public static void SpawnOnce(GameObject prefab, Vector3 position, Quaternion rotation, Vector3 scale, float lifetime)
    {
        if (prefab == null) return;

        GameObject effect = UnityEngine.Object.Instantiate(prefab, position, rotation);
        effect.transform.localScale = Vector3.Scale(prefab.transform.localScale, scale);

        ParticleSystem[] systems = effect.GetComponentsInChildren<ParticleSystem>();

        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            main.loop = false;
        }

        UnityEngine.Object.Destroy(effect, lifetime);
    }
}
