using System;
using UnityEngine;

// "조각의 몇 % 지점에서 검기를 날릴지" 한 줄
// 스킬 조각의 Waves에 둔다 (예: 검을 크게 내려치는 순간)
// 검기는 B 앞쪽 Forward m, 몸 가운데에서 Up m 위에서 생겨 B가 보는 방향으로 날아간다
// ToCenter를 켜면 스킬 중심(타겟) 쪽으로 날아가 그 자리에서 사라진다. 피해·불이 둘 다 0이면 보이기만 한다
// 시점은 클립 전체 길이 기준 0~1. 조각의 ClipStart 이하면 조각이 시작되자마자 날린다
[Serializable]
public class PlayerBWaveCue
{
    [Tooltip("날릴 시점 (클립 전체 길이 기준 0~1)")]
    [Range(0f, 1f)] public float At = 0f;

    [Tooltip("검기 프리팹 (PlayerBSwordWave가 붙어 있어야 한다)")]
    public PlayerBSwordWave Prefab;

    [Tooltip("B 앞쪽으로 얼마나 떨어진 곳에서 생기는지(m)")]
    public float Forward = 1f;

    [Tooltip("B 몸 가운데에서 얼마나 위에서 생기는지(m). 0 = 허리 높이")]
    public float Up = 0f;

    [Tooltip("켜면 스킬 중심(타겟) 쪽으로 날아가 그곳에 닿으면 사라진다. 끄면 B가 보는 방향으로 사거리까지")]
    public bool ToCenter = false;

    [Tooltip("검기를 앞뒤 축으로 기울이기(도). 0 = 가로, 45 / -45 = 대각선, 90 = 세로")]
    public float Roll = 0f;

    [Tooltip("날아가는 방향을 B가 보는 방향에서 좌우로 돌리기(도). + = 오른쪽. 여러 줄로 부채꼴을 만든다 (일반 공격 3타)")]
    public float Yaw = 0f;

    [Tooltip("적 하나에 주는 피해 (임시값). 피해·불이 둘 다 0이면 보이기만 한다")]
    [Min(0f)] public float Damage = 40f;

    [Tooltip("맞은 적마다 쌓을 불. 스킬 하나의 합이 30이 되게 나눈다 (기획서)")]
    [Min(0f)] public float ElementAmount = 30f;

    [Header("Size / Motion")]
    [Tooltip("크기 배율 (검기 모양·판정·바닥 흔적 모두). 1 = 프리팹 그대로 (E: 뒤 타일수록 크게)")]
    [Min(0.1f)] public float Scale = 1f;

    [Tooltip("나오자마자 거의 멈춘 듯 떠 있는 시간(초, 힘을 모으는 느낌). 0이면 바로 날아간다")]
    [Min(0f)] public float HoldTime = 0f;

    [Tooltip("떠 있는 동안 앞으로 천천히 밀리는 속도(m/s)")]
    [Min(0f)] public float HoldSpeed = 1.5f;

    [Tooltip("떠 있다가 튕겨 나가는 속도(m/s). 0이면 프리팹 속도")]
    [Min(0f)] public float DashSpeed = 0f;

    [Tooltip("다 날아가 박히는 순간 낼 연출 (흔들림·히트스톱). 비우면 없음")]
    public GameFeelProfile ArriveFeel;

    [Header("Mirror")]
    [Tooltip("스킬 중심을 기준으로 이 검기를 돌려 놓은 자리에서 같은 검기를 이 수만큼 더 날린다 (강화 E 분신의 검기). 보이기만 한다. 0이면 없음")]
    [Min(0)] public int MirrorCount = 0;

    // 검기를 만들어 날린다 (스킬·일반 공격이 같이 쓴다). B 앞 Forward m, 몸 가운데 Up m에서 생겨 보는 방향 + Yaw로 날아간다
    // center가 있고 ToCenter면 그쪽으로 돌려 거기까지만 날린다 (스킬 중심)
    public void Launch(Transform body, float damageScale, Vector3? center = null)
    {
        if (Prefab == null) return;

        Vector3 forward = body.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 position = body.position + forward * Forward + Vector3.up * Up;
        float maxRange = 0f;

        if (ToCenter && center.HasValue)
        {
            Vector3 toCenter = center.Value - position;
            toCenter.y = 0f;

            if (toCenter.sqrMagnitude > 0.01f)
            {
                forward = toCenter.normalized;
                maxRange = toCenter.magnitude;
            }
        }

        forward = Quaternion.AngleAxis(Yaw, Vector3.up) * forward;

        Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(0f, 0f, Roll);
        PlayerBSwordWave wave = UnityEngine.Object.Instantiate(Prefab, position, rotation);
        wave.SetMotion(Scale, HoldTime, HoldSpeed, DashSpeed, ArriveFeel);
        wave.Launch(body, Damage * damageScale, ElementAmount, maxRange);

        if (MirrorCount > 0 && center.HasValue) LaunchMirrors(body, position, rotation, center.Value, maxRange);
    }

    // 스킬 중심 둘레를 MirrorCount + 1로 나눈 각도만큼 돌린 자리에서 같은 검기를 날린다 (피해·불 없이 보이기만)
    private void LaunchMirrors(Transform body, Vector3 position, Quaternion rotation, Vector3 center, float maxRange)
    {
        float step = 360f / (MirrorCount + 1);

        for (int i = 1; i <= MirrorCount; i++)
        {
            Quaternion turn = Quaternion.AngleAxis(step * i, Vector3.up);
            Vector3 mirroredPosition = center + turn * (position - center);

            PlayerBSwordWave mirror = UnityEngine.Object.Instantiate(Prefab, mirroredPosition, turn * rotation);
            mirror.SetMotion(Scale, HoldTime, HoldSpeed, DashSpeed, null);
            mirror.Launch(body, 0f, 0f, maxRange);
        }
    }
}
