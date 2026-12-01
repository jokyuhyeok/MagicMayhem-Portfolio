using System.Collections;
using UnityEngine;

// 생성된 뒤 지정한 시간 동안 자식 오브젝트를 꺼 두었다가, 시간이 지나면 한꺼번에 켠다.
// 파티클뿐 아니라 시작 시점부터 도는 스크립트(카메라 흔들림 등)까지 같이 늦춰진다.
// 이펙트 안의 하이라이트(예: 시작 6초 뒤 레이저)를 스킬 동작에 맞출 때, 일찍 만들어 두고 이 지연으로 시작 시점만 늦춘다.
public class VfxStartDelay : MonoBehaviour
{
    [Tooltip("생성된 뒤 이펙트가 실제로 시작하기까지 기다리는 시간(초)")]
    [SerializeField, Min(0f)] private float _delay = 1f;

    private void Awake()
    {
        if (_delay <= 0f)
            return;

        for (int i = 0; i < transform.childCount; i++)
            transform.GetChild(i).gameObject.SetActive(false);

        StartCoroutine(Begin());
    }

    private IEnumerator Begin()
    {
        yield return new WaitForSeconds(_delay);

        for (int i = 0; i < transform.childCount; i++)
            transform.GetChild(i).gameObject.SetActive(true);
    }
}
