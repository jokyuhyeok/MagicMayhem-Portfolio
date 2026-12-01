using UnityEngine;

// 스킬 폭발 (E 납도 폭발): 정한 조각·시점에 시전마다 한 번 (PlayerBSkill이 new로 만들어 들고 있는다)
// 중심 주변 피해 + 연출 + 이펙트(B 발 높이 바닥에) + 폭발 샷. 강화가 불을 덮어쓰면 그 값 (오른쪽 E: 100 = 즉시 폭발 준비)
// 스킬 데이터에서 폭발을 켠 스킬만 쓴다
public class PlayerBSkillExplosion
{
    private readonly Transform _body;
    private PlayerBSkillData _skill;                      // 이번 시전의 데이터 (강화 스킬 데이터일 수 있다)
    private readonly PlayerBSkillMove _move;              // 스킬 중심
    private readonly PlayerBSkillCameraFocus _camera;     // 비어 있으면 폭발 샷 없음
    private readonly CharacterController _controller;     // B 몸. 발 높이를 구한다

    private bool _exploded; // 이번 시전에서 폭발했나

    public PlayerBSkillExplosion(Transform body, PlayerBSkillData skill, PlayerBSkillMove move, PlayerBSkillCameraFocus camera)
    {
        _body = body;
        _skill = skill;
        _move = move;
        _camera = camera;
        _controller = body.GetComponent<CharacterController>();
    }

    // 시전을 시작할 때. skill = 이번 시전의 데이터 (강화 스킬 데이터면 그 폭발을 쓴다)
    public void Reset(PlayerBSkillData skill)
    {
        _skill = skill;
        _exploded = false;
    }

    // 조각 진행 중 매 프레임: 폭발 조각의 폭발 시점이 지났으면 한 번 폭발한다
    // element = 적마다 쌓을 불 (원래 데이터의 강화 칸이 정한 값)
    public void Update(int pieceIndex, float progress, float damageScale, float element)
    {
        if (!_skill.UseExplosion || _exploded) return;
        if (pieceIndex != _skill.ExplosionPiece || progress < _skill.ExplosionTime) return;

        _exploded = true;

        PlayerBSkillAreaDamage.HitCircle(_move.Center, _skill.ExplosionRadius, _skill.ExplosionDamage * damageScale, element, _skill.ExplosionWallMask, _body);
        GameFeel.Play(_skill.ExplosionFeel);
        _skill.ExplosionEffect.Spawn(GetGroundCenter(), _body.forward);

        if (_camera != null && _skill.UseExplosionShot) _camera.RequestShot(_skill.ExplosionCameraShot);
    }

    // 이펙트를 낼 바닥 자리: 스킬 중심 높이는 B 기준점(몸 가운데, 바닥에서 약 1m 위)이라 B 발 높이로 내린다
    private Vector3 GetGroundCenter()
    {
        Vector3 center = _move.Center;

        if (_controller == null) return center;

        center.y = _body.position.y + _controller.center.y - _controller.height * 0.5f;
        return center;
    }
}
