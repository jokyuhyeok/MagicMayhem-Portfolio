using System;
using UnityEngine;

// 스킬 중심(타겟)에 이펙트를 한 번 내는 설정 (E의 납도 폭발 이펙트). 피해는 없다
// 에셋 이펙트의 원하는 부분만 쓸 수 있다: SkipTime만큼 건너뛰고 시작해서(중간부터) Lifetime 뒤에 바로 지운다
// 방향은 B가 보는 방향 기준
[Serializable]
public class PlayerBCenterEffect
{
    [Tooltip("이펙트 프리팹 (파티클). 반복 재생으로 만들어진 것도 한 번만 재생한다")]
    public GameObject Prefab;

    [Tooltip("높이(m, 스킬 중심 바닥 기준)")]
    public float Height = 0f;

    [Tooltip("B가 보는 방향 기준으로 위쪽 축으로 돌리기(도)")]
    public float Yaw = 0f;

    [Tooltip("앞뒤로 기울이기(도). 180 = 위아래 뒤집기 (땅에서 솟는 기둥을 하늘에서 내려오게)")]
    public float Tilt = 0f;

    [Tooltip("크기 배율. 1 = 프리팹 그대로")]
    [Min(0.01f)] public float Scale = 1f;

    [Tooltip("이펙트의 앞부분을 이만큼(초) 건너뛰고 중간부터 보여 준다. 0 = 처음부터")]
    [Min(0f)] public float SkipTime = 0f;

    [Tooltip("재생 속도 배율. 1 = 원래 속도, 0.5 = 2배 느리게 (스킬 동작 길이에 맞출 때)")]
    [Min(0.05f)] public float PlaySpeed = 1f;

    [Tooltip("이 시간(초)이 지나면 바로 지운다")]
    [Min(0.05f)] public float Lifetime = 1.5f;

    // 스킬 중심 바닥(center)에 낸다. forward = B가 보는 방향
    public void Spawn(Vector3 center, Vector3 forward)
    {
        if (Prefab == null) return;

        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;

        Quaternion rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        rotation = rotation * Quaternion.Euler(0f, Yaw, 0f) * Quaternion.Euler(Tilt, 0f, 0f);

        GameObject effect = UnityEngine.Object.Instantiate(Prefab, center + Vector3.up * Height, rotation);
        effect.transform.localScale = Prefab.transform.localScale * Scale;

        ParticleSystem[] systems = effect.GetComponentsInChildren<ParticleSystem>();

        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            main.loop = false;
            main.simulationSpeed = main.simulationSpeed * PlaySpeed;
        }

        // 중간부터: 앞부분을 한꺼번에 계산해 두고 이어서 재생한다
        if (SkipTime > 0f && systems.Length > 0)
        {
            for (int i = 0; i < systems.Length; i++)
            {
                systems[i].Simulate(SkipTime, false, true);
                systems[i].Play(false);
            }
        }

        UnityEngine.Object.Destroy(effect, Lifetime);
    }
}
