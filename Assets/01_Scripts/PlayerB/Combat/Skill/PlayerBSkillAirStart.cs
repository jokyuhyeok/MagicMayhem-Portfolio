using UnityEngine;

// 공중에서 스킬을 눌렀을 때의 시작 단계 (PlayerBSkill이 쓴다, MonoBehaviour 아님)
// 흐름: 바로 아래(살짝 앞)로 내리꽂기(PlayerBDive) → 착지 "팡"(연출·이펙트, 피해 없음) → 이펙트가 보일 시간 대기 → 끝
// 끝나면 PlayerBSkill이 땅에서 누른 것과 똑같이 스킬을 시작한다
// 이 동안 사용권은 이미 스킬이 갖고 있어서 스킬 데이터의 보호(슈퍼아머·회피 취소)가 그대로 적용된다
// 수치는 공통 스탯(PlayerBStat의 공중 스킬 칸)을 네 스킬이 같이 쓴다
public class PlayerBSkillAirStart
{
    private const float BlendTime = 0.05f;      // 앞 모션과 섞는 시간(초)
    private const float EffectLifetime = 2f;    // 착지 이펙트를 지우는 시간(초)

    private enum Phase
    {
        None,
        Dive,  // 내리꽂는 중
        Pause  // 착지 후 이펙트가 보일 시간
    }

    private readonly Transform _body;
    private readonly PlayerBAnimator _animator;
    private readonly PlayerBDive _dive;

    private Phase _phase;
    private float _pauseTimer; // 0 이하가 되면 스킬 시작

    // 공중 시작 단계가 진행 중인가 (true인 동안 스킬 조각은 아직 시작하지 않는다)
    public bool IsActive => _phase != Phase.None;

    public PlayerBSkillAirStart(Transform body, PlayerBMotor motor, PlayerBAnimator animator)
    {
        _body = body;
        _animator = animator;
        _dive = new PlayerBDive(motor, body, null); // 착지 지점은 바로 아래라 적을 찾지 않는다
    }

    // 내리꽂기 시작 (몸 방향은 부르기 전에 정해 둔다)
    public void Begin()
    {
        Vector3 forward = _body.forward;
        forward.y = 0f;
        Vector3 point = _body.position + forward.normalized * PlayerBStat.AirSkill.ForwardOffset;

        _dive.Begin(point, PlayerBStat.AirSkill.DiveTime, PlayerBStat.AirSkill.MinDiveSpeed);
        _phase = Phase.Dive;
        PlayState(PlayerBStat.AirSkill.DiveState);
    }

    // 매 프레임 진행한다. 스킬을 시작해도 되면 true (한 번만)
    public bool Tick(float deltaTime)
    {
        if (_phase == Phase.Dive)
        {
            if (_dive.Tick(deltaTime)) Land();
            return false;
        }

        if (_phase != Phase.Pause) return false;

        _pauseTimer -= deltaTime;

        if (_pauseTimer > 0f) return false;

        _phase = Phase.None;
        return true;
    }

    // 끊기거나 꺼졌을 때: 중력을 다시 켜고 처음으로
    public void Cancel()
    {
        _dive.End();
        _phase = Phase.None;
    }

    // 착지 "팡": 연출 + 이펙트 (피해 없음: 스킬 피해 총량이 바뀌지 않게) → 대기 시작
    private void Land()
    {
        _dive.End();

        if (PlayerBStat.AirSkill.LandFeel != null) GameFeel.Play(PlayerBStat.AirSkill.LandFeel);

        GameObject effectPrefab = PlayerBStat.AirSkill.LandEffect;

        if (effectPrefab != null)
        {
            GameObject effect = Object.Instantiate(effectPrefab, _body.position, _body.rotation);
            Object.Destroy(effect, EffectLifetime);
        }

        _pauseTimer = PlayerBStat.AirSkill.LandPause;
        _phase = Phase.Pause;
        PlayState(PlayerBStat.AirSkill.LandState);
    }

    // 상태가 있을 때만 재생한다 (없으면 지금 모션 그대로)
    private void PlayState(string stateName)
    {
        if (_animator.HasState(stateName)) _animator.PlayAction(stateName, BlendTime, 0f, 1f);
    }
}
