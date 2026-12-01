using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// 스킬 한 개의 단계별 타이밍을 초 단위로 보여 주고 어긋난 곳을 경고한다 (메뉴: PlayerA/Skill/Timeline).
// 보여 주는 것: 단계의 실제 재생 시간, 클립의 애니메이션 이벤트(OnFire 등) 시점, 큐/효과가 나가는 시점, 이동 효과의 도착 시점.
// 큐 시점이 정규화 시간(0~1)이라 클립, 끝 지점, 속도를 바꿀 때마다 손으로 다시 계산해야 하던 일을 대신한다.
// 반복 구간 가속은 반영하지 않는다 (단계의 기본 속도만 쓴다).
public class SkillTimelineWindow : EditorWindow
{
    // 타격 이벤트와 연출 시점이 이만큼(초) 넘게 벌어지면 눈에 띄게 표시한다
    private const float HitGapWarnSeconds = 0.1f;
    private const string ControllerSearch = "PlayerAController t:AnimatorController";

    private PlayerASkillData _skill;
    private AnimatorController _controller;
    private Vector2 _scroll;
    private string _report = "";
    private int _warnCount;

    [MenuItem("PlayerA/Skill/Timeline")]
    private static void Open()
    {
        GetWindow<SkillTimelineWindow>("Skill Timeline");
    }

    private void OnEnable()
    {
        if (_controller != null)
            return;

        string[] guids = AssetDatabase.FindAssets(ControllerSearch);

        if (guids.Length > 0)
            _controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AssetDatabase.GUIDToAssetPath(guids[0]));
    }

    private void OnGUI()
    {
        _skill = (PlayerASkillData)EditorGUILayout.ObjectField("스킬", _skill, typeof(PlayerASkillData), false);
        _controller = (AnimatorController)EditorGUILayout.ObjectField("Animator Controller", _controller, typeof(AnimatorController), false);

        if (GUILayout.Button("분석") && _skill != null && _controller != null)
            Analyze();

        if (_warnCount > 0)
            EditorGUILayout.HelpBox($"경고 {_warnCount}개 (아래 '!' 줄)", MessageType.Warning);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        EditorGUILayout.SelectableLabel(_report, EditorStyles.textArea, GUILayout.ExpandHeight(true), GUILayout.MinHeight(400f));
        EditorGUILayout.EndScrollView();
    }

    private void Analyze()
    {
        var text = new StringBuilder();
        var serialized = new SerializedObject(_skill);
        SerializedProperty steps = serialized.FindProperty("_steps");
        float clock = 0f;

        _warnCount = 0;

        for (int i = 0; i < steps.arraySize; i++)
        {
            SerializedProperty step = steps.GetArrayElementAtIndex(i);
            string state = step.FindPropertyRelative("StateName").stringValue;
            string id = step.FindPropertyRelative("Id").stringValue;
            float start = step.FindPropertyRelative("StartNormalizedTime").floatValue;
            float end = step.FindPropertyRelative("EndNormalizedTime").floatValue;
            float speed = Mathf.Max(0.1f, step.FindPropertyRelative("Speed").floatValue);
            AnimationClip clip = FindClip(state);

            if (clip == null)
            {
                text.AppendLine($"[{i}] {Label(id, state)}: Animator에서 상태 '{state}'의 클립을 찾지 못함");
                Warn(text, "상태 이름이 Controller에 없거나 블렌드 트리라 길이를 못 구함");
                continue;
            }

            float duration = clip.length * Mathf.Max(0.05f, end - start) / speed;

            text.AppendLine($"[{i}] {Label(id, state)}  클립 {clip.name} {clip.length:F2}s  구간 {start:F2}~{end:F2}  속도 x{speed:F2}  => {duration:F2}s  (스킬 {clock:F2}s ~ {clock + duration:F2}s)");

            AnimationEvent[] events = AnimationUtility.GetAnimationEvents(clip);
            var fireTimes = new List<float>();

            foreach (AnimationEvent clipEvent in events)
            {
                float real = (clipEvent.time - start * clip.length) / speed;
                string tag = clipEvent.functionName + (string.IsNullOrEmpty(clipEvent.stringParameter) ? "" : "(" + clipEvent.stringParameter + ")");

                if (clipEvent.time > end * clip.length + 0.0001f)
                {
                    text.AppendLine($"      이벤트 {tag} @{real:F2}s");
                    Warn(text, $"{tag}가 단계 끝({end:F2}) 뒤라 불리지 않음");
                    continue;
                }

                if (real < 0f)
                {
                    text.AppendLine($"      이벤트 {tag} @{real:F2}s (시작 지점 앞이라 불리지 않음)");
                    continue;
                }

                text.AppendLine($"      이벤트 {tag} @{real:F2}s");

                if (clipEvent.functionName == "OnFire")
                    fireTimes.Add(real);
            }

            ListCues(text, step.FindPropertyRelative("Cues"), "Profile", duration, speed, events, fireTimes);
            ListCues(text, step.FindPropertyRelative("Effects"), "Effect", duration, speed, events, fireTimes);

            clock += duration;
        }

        text.AppendLine($"\n스킬 전체 약 {clock:F2}s");
        _report = text.ToString();
    }

    // 큐나 효과 한 줄씩: 시점(초), 가장 가까운 OnFire와의 차이, 이동 효과면 도착 시점
    private void ListCues(StringBuilder text, SerializedProperty list, string assetField, float duration, float speed, AnimationEvent[] events, List<float> fireTimes)
    {
        for (int k = 0; k < list.arraySize; k++)
        {
            SerializedProperty cue = list.GetArrayElementAtIndex(k);
            Object asset = cue.FindPropertyRelative(assetField).objectReferenceValue;
            bool byEvent = cue.FindPropertyRelative("UseAnimationEvent").boolValue;
            string eventName = cue.FindPropertyRelative("EventName").stringValue;
            float at = cue.FindPropertyRelative("NormalizedTime").floatValue * duration;
            string name = asset != null ? asset.name : "(비어 있음)";

            if (byEvent)
            {
                text.AppendLine($"      - {name}  이벤트 '{eventName}'");

                if (!HasEvent(events, eventName))
                    Warn(text, $"{name}이 기다리는 이벤트 '{eventName}'가 클립에 없음");

                continue;
            }

            string gap = "";
            float nearest = Nearest(fireTimes, at);

            // 시작 순간(0초)에 나가는 효과는 타격과 무관하므로 차이를 적지 않는다
            if (fireTimes.Count > 0 && at > 0.001f)
                gap = $"  (가장 가까운 OnFire와 {at - nearest:+0.00;-0.00}s)";

            text.AppendLine($"      - {name}  @{at:F2}s{gap}");

            // 이동 효과: 도착이 첫 타격보다 늦으면 닿기 전에 때리게 된다
            float travel = TravelSeconds(asset);

            if (travel > 0f && fireTimes.Count > 0)
            {
                float arrive = at + travel / speed;
                text.AppendLine($"          이동 도착 약 {arrive:F2}s (첫 OnFire {fireTimes[0]:F2}s)");

                if (arrive > fireTimes[0] + 0.02f)
                    Warn(text, $"{name}의 이동이 첫 타격 뒤({arrive - fireTimes[0]:F2}s)에 끝남: 닿기 전에 때림");
            }
            else if (at > 0.001f && Mathf.Abs(at - nearest) > HitGapWarnSeconds && fireTimes.Count > 0 && asset is GameFeelProfile)
            {
                text.AppendLine($"          (참고) 타격과 {Mathf.Abs(at - nearest):F2}s 벌어짐");
            }
        }
    }

    // 이동 효과의 _duration 필드(초). 없으면 0
    private static float TravelSeconds(Object asset)
    {
        if (asset == null)
            return 0f;

        SerializedProperty duration = new SerializedObject(asset).FindProperty("_duration");

        return duration != null && duration.propertyType == SerializedPropertyType.Float ? duration.floatValue : 0f;
    }

    private static bool HasEvent(AnimationEvent[] events, string eventName)
    {
        foreach (AnimationEvent clipEvent in events)
        {
            if (clipEvent.stringParameter == eventName || clipEvent.functionName == eventName)
                return true;
        }

        return false;
    }

    private static float Nearest(List<float> times, float value)
    {
        float best = float.MaxValue;
        float bestValue = value;

        foreach (float time in times)
        {
            if (Mathf.Abs(time - value) < best)
            {
                best = Mathf.Abs(time - value);
                bestValue = time;
            }
        }

        return bestValue;
    }

    private void Warn(StringBuilder text, string message)
    {
        _warnCount++;
        text.AppendLine("      ! " + message);
    }

    private static string Label(string id, string state)
    {
        return string.IsNullOrEmpty(id) || id == state ? state : $"{id} ({state})";
    }

    private AnimationClip FindClip(string stateName)
    {
        foreach (AnimatorControllerLayer layer in _controller.layers)
        {
            foreach (ChildAnimatorState child in layer.stateMachine.states)
            {
                if (child.state.name == stateName && child.state.motion is AnimationClip clip)
                    return clip;
            }
        }

        return null;
    }
}
