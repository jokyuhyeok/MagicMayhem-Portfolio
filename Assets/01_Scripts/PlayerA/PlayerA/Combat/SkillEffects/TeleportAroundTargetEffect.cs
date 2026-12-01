using UnityEngine;

// 기준점(타겟, 없으면 가상 지점) 주위의 정해진 자리로 순간이동한다.
//
// 자리는 시전 순간의 축(SkillContext.Axis) 기준으로 정한다. 축은 플레이어에서 기준점으로 향하는 수평 방향이다.
//   X = 축의 오른쪽(+) / 왼쪽(-)   Y = 높이   Z = 축 방향으로 기준점 너머(+) / 이쪽(-)
//   예) (-3, 1.5, 0) = 타겟의 왼쪽 3m, 위로 1.5m.   (3, 1.5, 0) = 오른쪽 3m
// 중간에 벽 같은 장애물이 있으면 그 앞에서 멈춘다 (벽 안으로 들어가지 않는다). 기준점이 된 타겟 자신의 몸은 장애물로 보지 않는다.
[CreateAssetMenu(fileName = "TeleportAroundTarget", menuName = "PlayerA/Skill Effect/Teleport Around Target")]
public class TeleportAroundTargetEffect : SkillEffect
{
    [Label("자리(X 좌우, Y 높이, Z 앞뒤)", "시전 순간의 축 기준. X +오른쪽 / -왼쪽, Y +위, Z +기준점 너머 / -이쪽")]
    [SerializeField] private Vector3 _offset = new Vector3(-3f, 1.5f, 0f);

    [Label("자리 랜덤 범위(±)", "자리의 X, Y, Z에 매번 -값~+값 사이의 무작위 값을 더한다. 0이면 항상 같은 자리")]
    [SerializeField] private Vector3 _randomRange = new Vector3(0.5f, 0.3f, 0.5f);

    [Label("발 ~ 조준 위치 높이(m)", "타겟의 조준 위치(보통 가슴)에서 발 높이까지의 차이. 자리의 Y는 발 기준이라 이 값을 뺀다")]
    [SerializeField] private float _feetBelowAim = 1f;

    [Label("장애물 레이어", "이 레이어에 막히면 그 앞에서 멈춘다. 플레이어 자신은 자동으로 제외된다")]
    [SerializeField] private LayerMask _obstacleMask = ~0;

    [Label("장애물 검사 반지름(m)", "플레이어 몸 굵기쯤으로 둔다")]
    [SerializeField] private float _clearanceRadius = 0.4f;

    [Label("이동 후 기준점 바라보기", "끄면 몸 방향은 그대로 둔다")]
    [SerializeField] private bool _faceAfter = true;

    private void OnValidate()
    {
        _clearanceRadius = Mathf.Max(0.05f, _clearanceRadius);
        _randomRange = Vector3.Max(_randomRange, Vector3.zero);
    }
    // 설정한 자리에 무작위 차이를 더한다 (매번 조금씩 다른 자리로 가게 한다)
    private Vector3 PickOffset()
    {
        return _offset + new Vector3(
            Random.Range(-_randomRange.x, _randomRange.x),
            Random.Range(-_randomRange.y, _randomRange.y),
            Random.Range(-_randomRange.z, _randomRange.z));
    }


    public override void Execute(SkillContext context)
    {
        Vector3 feet = SkillPlacement.GetFeetAroundTarget(context, PickOffset(), _feetBelowAim, _obstacleMask, _clearanceRadius);

        context.Motor.Teleport(feet);

        if (_faceAfter)
            context.SetFacing(context.AnchorPosition - context.Caster.position);
    }
}
