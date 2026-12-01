using System;
using UnityEngine;

// 인스펙터에 변수명 대신 한글 이름(과 설명)을 보여 준다.
// 사용: [Label("이동 속도", "초당 이동 거리(m/s)")] public float moveSpeed;
// 같은 클래스의 bool 필드가 켜져 있을 때만 보이게 하려면: [Label("힘", "설명", ShowIf = nameof(UseForce))]
// 꺼져 있을 때만 보이게 하려면 이름 앞에 !를 붙인다: [Label("시점", "설명", ShowIf = "!" + nameof(UseEvent))]
[AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
public class LabelAttribute : PropertyAttribute
{
    public readonly string Label;
    public readonly string Tooltip;

    // 같은 클래스 안의 bool 필드 이름. 지정하면 그 값이 true일 때만 인스펙터에 보인다 (이름 앞에 !를 붙이면 false일 때만 보인다)
    public string ShowIf;

    public LabelAttribute(string label, string tooltip = "")
    {
        Label = label;
        Tooltip = tooltip;
    }
}
