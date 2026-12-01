using UnityEngine;

// 게임필을 내는 쪽(캐릭터)이 구현한다. GameFeel이 이걸 보고 연출을 낼지, 어디에 낼지 한 곳에서 정한다.
public interface IFeelSource
{
    // 파티에서 조작 중인 캐릭터(본체)만 true를 돌려주면 된다. 교체돼 빠진 캐릭터의 연출은 GameFeel이 알아서 막는다
    bool IsControlled { get; }

    // VFX를 만들 기준 위치/방향 (보통 캐릭터의 몸 중심). 맞은 지점을 따로 넘기지 않았을 때 쓴다
    Transform FeelAnchor { get; }

    // 머티리얼 연출을 받을 대상 (없으면 null: 머티리얼 연출은 건너뛴다)
    FeelMaterialTarget FeelMaterials { get; }
}
