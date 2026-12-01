using Spawn.Wave;
using UnityEngine;

// 보상 NPC가 나타날 때 한 번만, 웨이브 입구(플레이어가 들어온 쪽)를 바라보게 돌려 둔다. 이후로는 돌지 않는다.
// 입구는 부모 WavePoint 아래의 WaveTrigger(진입 감지 영역)다. 없으면(속성 웨이브 등) 나타나는 순간의 플레이어 위치를 쓴다.
public class NpcFaceWaveEntrance : MonoBehaviour
{
    [SerializeField] private Transform _lookTarget;  // 직접 지정하면 이 위치를 바라본다
    [SerializeField] private float _yawOffset;       // 모델 정면이 +Z가 아닐 때 보정 각도

    private void OnEnable()
    {
        Face();
    }

    public void Face()
    {
        Vector3? target = FindTarget();

        if (!target.HasValue)
        {
            return;
        }

        Vector3 delta = target.Value - transform.position;
        delta.y = 0f;

        if (delta.sqrMagnitude < 0.01f)
        {
            return;
        }

        transform.rotation = Quaternion.LookRotation(delta) * Quaternion.Euler(0f, _yawOffset, 0f);
    }

    private Vector3? FindTarget()
    {
        if (_lookTarget != null)
        {
            return _lookTarget.position;
        }

        WavePoint wave = GetComponentInParent<WavePoint>(true);

        if (wave != null)
        {
            WaveTrigger trigger = wave.GetComponentInChildren<WaveTrigger>(true);

            if (trigger != null)
            {
                return trigger.TryGetComponent(out Collider area) ? area.bounds.center : trigger.transform.position;
            }
        }

        PartyManager party = FindFirstObjectByType<PartyManager>();

        if (party != null && party.Current != null && party.Current.Transform != null)
        {
            return party.Current.Transform.position;
        }

        return null;
    }
}
