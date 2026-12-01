using UnityEngine;

// 총구 위치를 아는 쪽(PlayerAFire)이 구현한다. 총구 기준 VFX(FeelVfx의 기준 = LeftMuzzle / RightMuzzle)가 이것으로 총구를 찾는다.
public interface IFeelMuzzles
{
    // 총구 번호(0 = 왼쪽, 1 = 오른쪽)의 Transform. 연결되지 않았거나 잘못된 번호면 null
    Transform GetFirePoint(int index);
}
