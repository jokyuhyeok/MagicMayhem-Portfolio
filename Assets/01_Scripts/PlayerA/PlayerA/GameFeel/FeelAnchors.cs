using UnityEngine;

// 타겟 기준 VFX(FeelVfx의 기준 = Target)가 쓸 기준. 타겟의 Transform이 있으면 그 위치와 방향을 따르고,
// 없으면 Point(월드 지점)를 쓴다. 둘 다 없으면(default) 타겟 기준 VFX는 만들지 않는다
public readonly struct FeelTarget
{
    public readonly Transform Transform;
    public readonly Vector3? Point;

    public FeelTarget(Transform transform, Vector3? point = null)
    {
        Transform = transform;
        Point = point;
    }
}

// 눈에 보이는 연출(VFX, 머티리얼)이 기준으로 삼을 것들. 연출을 낼 때 하나 만들어 GameFeel -> GameFeelRunner -> FeelVisualPlayer로 그대로 넘긴다.
// 기준이 더 늘어도 이 구조체에 필드만 더하면 중간 단계의 인자는 바뀌지 않는다
public readonly struct FeelAnchors
{
    // 연출을 낸 캐릭터의 기준 위치 (FeelVfx의 기준 = Source). 보통 몸 중심
    public readonly Transform Source;

    // 맞은 지점 같은 월드 위치. 있으면 캐릭터 기준 World VFX가 이 지점에 생긴다
    public readonly Vector3? HitPoint;

    // 머티리얼 펄스를 받을 대상. 없으면 머티리얼 연출은 건너뛴다
    public readonly FeelMaterialTarget Materials;

    // 타겟 기준 VFX가 쓸 기준
    public readonly FeelTarget Target;

    public FeelAnchors(Transform source, Vector3? hitPoint, FeelMaterialTarget materials, FeelTarget target)
    {
        Source = source;
        HitPoint = hitPoint;
        Materials = materials;
        Target = target;
    }
}
