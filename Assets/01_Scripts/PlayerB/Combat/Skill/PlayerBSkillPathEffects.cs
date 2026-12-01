using System.Collections.Generic;
using UnityEngine;

// 돌진이 지나온 자리를 따라 이펙트를 남긴다 (Q): 돌진 조각의 Path.Effects (PlayerBSkill이 new로 만들어 들고 있는다)
// 이펙트는 B가 이미 지나간 자리에만 생긴다 → B 앞으로 튀어나가지 않는다
//   FollowBody = 켜면 돌진 동안 B에 붙여 끌고 다닌다 (월드 공간 파티클이 지나온 자리에 선을 남긴다). 돌진이 끝나면 떼어 내 Lifetime 뒤 지운다
//   끄면 B가 Spacing만큼 지나갈 때마다 그 칸에 하나씩 놓는다 (바닥 번개 등). Length가 있으면 칸 길이에 맞춰 앞뒤로 늘인다
// 돌진이 끝나는 시점(Path.At)에 남은 칸을 마저 채우고 끝낸다. 스킬이 끝나거나 끊기면 붙여 둔 것도 떼어 낸다
public class PlayerBSkillPathEffects
{
    private const float MinLastSegment = 0.2f; // 마지막 남은 칸이 이보다 짧으면 놓지 않는다

    private readonly Transform _body;
    private readonly CharacterController _controller; // B 발 높이
    private readonly List<GameObject> _attached = new List<GameObject>();      // B에 붙여 끌고 다니는 이펙트
    private readonly List<float> _attachedLifetimes = new List<float>();       // 떼어 낸 뒤 지울 때까지 (같은 순서)
    private readonly List<Vector3> _lastDrops = new List<Vector3>();           // 이펙트 줄마다 마지막으로 놓은 칸 끝 (바닥 높이)
    private readonly List<bool> _dropped = new List<bool>();                   // 이펙트 줄마다 첫 칸을 놓았나 (첫 칸만 뒤로 늘인다)

    private PlayerBPathCue _path; // 지금 조각의 길 연출 (없거나 끝났으면 null)

    public PlayerBSkillPathEffects(Transform body)
    {
        _body = body;
        _controller = body.GetComponent<CharacterController>();
    }

    // --------------------- 스킬이 부르는 함수 --------------------------------------------

    // 조각이 시작될 때: 앞 조각 것을 정리하고, 길 연출이 있는 돌진 조각이면 붙일 것은 붙이고 출발 자리를 기억한다
    public void BeginPiece(PlayerBMotionPiece piece)
    {
        Stop();

        PlayerBPathCue path = piece.Path;

        if (path == null || !path.Enabled || path.Effects == null || path.Effects.Length == 0) return;

        _path = path;
        Vector3 feet = GetFeet();

        for (int i = 0; i < path.Effects.Length; i++)
        {
            _lastDrops.Add(feet);
            _dropped.Add(false);

            PlayerBPathEffect effect = path.Effects[i];

            if (effect.FollowBody && effect.Prefab != null) Attach(effect);
        }
    }

    // 조각 진행 중: 지나온 만큼 칸을 놓고, 돌진이 끝나는 시점이면 남은 칸을 채우고 끝낸다
    public void UpdatePiece(float progress)
    {
        if (_path == null) return;

        bool finished = progress >= _path.At;
        DropAlong(finished);

        if (finished) Stop();
    }

    // 스킬이 끝나거나 끊길 때, 다음 조각이 시작될 때: 붙여 둔 것을 떼어 낸다 (이미 남긴 선은 Lifetime 동안 남는다)
    public void Stop()
    {
        for (int i = 0; i < _attached.Count; i++)
        {
            GameObject effect = _attached[i];

            if (effect == null) continue;

            ParticleSystem[] systems = effect.GetComponentsInChildren<ParticleSystem>();

            for (int k = 0; k < systems.Length; k++) systems[k].Stop(false, ParticleSystemStopBehavior.StopEmitting);

            effect.transform.SetParent(null, true);
            Object.Destroy(effect, _attachedLifetimes[i]);
        }

        _attached.Clear();
        _attachedLifetimes.Clear();
        _lastDrops.Clear();
        _dropped.Clear();
        _path = null;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // B에 붙인다: 발 높이 + Height, 몸 방향 그대로 (안의 파티클은 월드 공간이라 지나온 자리에 남는다)
    private void Attach(PlayerBPathEffect effect)
    {
        GameObject instance = Object.Instantiate(effect.Prefab, _body);
        instance.transform.localPosition = new Vector3(0f, GetFeetOffset() + effect.Height, 0f);
        instance.transform.localRotation = Quaternion.identity;
        instance.transform.localScale = effect.Prefab.transform.localScale * effect.Scale;

        _attached.Add(instance);
        _attachedLifetimes.Add(effect.Lifetime);
    }

    // 놓는 이펙트마다: 마지막 칸 끝에서 지금 발까지 Spacing만큼씩 칸을 놓는다. final이면 남은 짧은 칸도 놓는다
    private void DropAlong(bool final)
    {
        Vector3 feet = GetFeet();

        for (int i = 0; i < _path.Effects.Length; i++)
        {
            PlayerBPathEffect effect = _path.Effects[i];

            if (effect.FollowBody || effect.Prefab == null) continue;

            Vector3 last = _lastDrops[i];
            Vector3 along = feet - last;
            along.y = 0f;

            float distance = along.magnitude;

            if (distance < 0.0001f) continue;

            Vector3 direction = along / distance;

            while (distance >= effect.Spacing)
            {
                Drop(i, effect, last, direction, effect.Spacing);
                last += direction * effect.Spacing;
                distance -= effect.Spacing;
            }

            // 마지막 칸: 남은 길이에 앞으로 늘일 만큼을 더한다 (띠 이펙트만)
            float front = effect.Length > 0f ? effect.ExtendFront : 0f;

            if (final && distance + front >= MinLastSegment)
            {
                Drop(i, effect, last, direction, distance + front);
                last += direction * distance;
            }

            _lastDrops[i] = last;
        }
    }

    // i번째 이펙트 줄의 칸 하나. 그 줄의 첫 칸이면 뒤로 ExtendBack만큼 늘여 시작한다 (띠 이펙트만)
    private void Drop(int i, PlayerBPathEffect effect, Vector3 start, Vector3 direction, float length)
    {
        if (!_dropped[i] && effect.Length > 0f)
        {
            start -= direction * effect.ExtendBack;
            length += effect.ExtendBack;
        }

        _dropped[i] = true;
        SpawnSegment(effect, start, direction, length);
    }

    // 칸 하나: start에서 direction 쪽으로 length만큼. Length가 있으면 칸 시작에 두고 앞뒤로 칸 길이만큼 늘이고, 없으면 칸 가운데에 그대로
    // E 검기가 날아온 길에 같은 바닥 흔적을 깔 때도 쓴다 (PlayerBSwordWave)
    // sizeScale = 이펙트 크기에 더 곱할 배율 (길이 방향은 칸 길이에 맞춘다)
    public static void SpawnSegment(PlayerBPathEffect effect, Vector3 start, Vector3 direction, float length, float sizeScale = 1f)
    {
        Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
        Vector3 position = start + Vector3.up * effect.Height;
        float size = effect.Scale * sizeScale;
        Vector3 scale = new Vector3(size, size, size);

        if (effect.Length > 0f) scale.z = length / effect.Length;
        else position += direction * (length * 0.5f);

        PlayerBEffectCue.SpawnOnce(effect.Prefab, position, rotation, scale, effect.Lifetime);
    }

    // 지금 발 자리 (B 기준점은 몸 가운데라서 발 높이로 내린다)
    private Vector3 GetFeet()
    {
        return _body.position + Vector3.up * GetFeetOffset();
    }

    private float GetFeetOffset()
    {
        if (_controller == null) return 0f;

        return _controller.center.y - _controller.height * 0.5f;
    }
}
