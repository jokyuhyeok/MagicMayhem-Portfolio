using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace UI.EditorTools
{
    // 열려 있는 씬에 튜토리얼 진행에 필요한 오브젝트를 한 번에 만들고 서로 연결한다.
    // 메뉴: Tools > Tutorial > Set Up Tutorial In Open Scene
    // 만드는 것: TutorialFlow(기본 7단계), TutorialCanvas(화면 안내·목표 문구), 이동 표시, 첫 이동 지점.
    // 씬에 이미 있는 PartyManager와 NpcDialogueView(하단 대화창)는 찾아서 연결만 한다. 없으면 경고로 알려 준다.
    // 실행 후 Ctrl+Z 한 번으로 되돌릴 수 있다.
    public static class TutorialSceneSetup
    {
        private const float PointDistance = 8f;

        [MenuItem("Tools/Tutorial/Set Up Tutorial In Open Scene")]
        public static void Setup()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Tutorial] 플레이를 멈춘 뒤 실행하세요.");

                return;
            }

            if (Object.FindFirstObjectByType<TutorialFlow>(FindObjectsInactive.Include) != null)
            {
                Debug.LogWarning("[Tutorial] 이 씬에는 이미 TutorialFlow가 있습니다. 중복 생성을 막기 위해 중단합니다.");

                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Set Up Tutorial");
            int undoGroup = Undo.GetCurrentGroup();

            PartyManager party = Object.FindFirstObjectByType<PartyManager>(FindObjectsInactive.Include);
            NpcDialogueView dialogue = Object.FindFirstObjectByType<NpcDialogueView>(FindObjectsInactive.Include);

            TutorialPromptView promptView = CreatePromptCanvas();
            Transform marker = CreateMarker();
            Transform point = CreateMovePoint();

            GameObject flowObject = new GameObject("TutorialFlow");
            Undo.RegisterCreatedObjectUndo(flowObject, "Create TutorialFlow");
            TutorialFlow flow = Undo.AddComponent<TutorialFlow>(flowObject);
            Undo.RecordObject(flow, "Fill Tutorial Steps");
            flow.FillDefaultSteps();

            SerializedObject flowSerialized = new SerializedObject(flow);
            flowSerialized.FindProperty("_dialogue").objectReferenceValue = dialogue;
            flowSerialized.FindProperty("_prompt").objectReferenceValue = promptView;
            flowSerialized.FindProperty("_marker").objectReferenceValue = marker;
            flowSerialized.FindProperty("_party").objectReferenceValue = party;

            SerializedProperty steps = flowSerialized.FindProperty("_steps");

            if (steps.arraySize > 1)
            {
                steps.GetArrayElementAtIndex(1).FindPropertyRelative("Point").objectReferenceValue = point;
            }

            flowSerialized.ApplyModifiedProperties();

            if (dialogue != null)
            {
                // 미리보기 키(1·2·3·0·F)가 튜토리얼의 F 입력과 겹치지 않게 끈다.
                SerializedObject dialogueSerialized = new SerializedObject(dialogue);
                SerializedProperty preview = dialogueSerialized.FindProperty("_previewKeys");

                if (preview != null)
                {
                    preview.boolValue = false;
                    dialogueSerialized.ApplyModifiedProperties();
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(flowObject.scene);
            Selection.activeObject = flowObject;

            bool hasMinimap = Object.FindFirstObjectByType<MinimapView>(FindObjectsInactive.Include) != null;

            Debug.Log("[Tutorial] 설정 완료. 씬을 저장하세요.\n"
                + $"- 미니맵(MinimapView): {(hasMinimap ? "씬에 있음 → 이동 지점이 목표 표식으로 표시됨" : "이 씬에는 없음 → CombatHUD 프리팹을 씬에 넣고 미니맵 데이터를 연결해야 목표 표식이 보임")}\n"
                + $"- PartyManager: {(party != null ? "연결됨" : "없음 → TutorialFlow의 Party에 직접 연결 필요")}\n"
                + $"- 대화창(NpcDialogueView): {(dialogue != null ? "연결됨 (미리보기 키는 껐음)" : "없음 → 하단 대화창을 씬에 두고 Dialogue에 연결 필요")}\n"
                + "- 이동 지점(Tutorial_Point_Move)은 플레이어 앞 약 8m입니다. 원하는 위치로 옮기세요.\n"
                + "- 공격·회피·처치는 각 코드에서 TutorialFlow.Report(\"EnemyKilled\") 등으로 알려야 다음 단계로 넘어갑니다.",
                flowObject);
        }

        private static TutorialPromptView CreatePromptCanvas()
        {
            GameObject canvasObject = new GameObject("TutorialCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(TutorialPromptView));
            Undo.RegisterCreatedObjectUndo(canvasObject, "Create TutorialCanvas");

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 화면 안내: 위쪽 중앙
            CreateTextBlock(canvasObject.transform, "Prompt", out GameObject promptRoot, out TMP_Text promptText,
                new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(760f, 76f), 36f);

            // 목표: 왼쪽 미니맵 아래. 위치는 HUD에 맞게 옮긴다.
            CreateTextBlock(canvasObject.transform, "Objective", out GameObject objectiveRoot, out TMP_Text objectiveText,
                new Vector2(0f, 1f), new Vector2(40f, -360f), new Vector2(420f, 56f), 26f);

            TutorialPromptView view = canvasObject.GetComponent<TutorialPromptView>();
            SerializedObject serialized = new SerializedObject(view);
            serialized.FindProperty("_promptRoot").objectReferenceValue = promptRoot;
            serialized.FindProperty("_promptText").objectReferenceValue = promptText;
            serialized.FindProperty("_objectiveRoot").objectReferenceValue = objectiveRoot;
            serialized.FindProperty("_objectiveText").objectReferenceValue = objectiveText;
            serialized.ApplyModifiedProperties();

            promptRoot.SetActive(false);
            objectiveRoot.SetActive(false);

            return view;
        }

        private static void CreateTextBlock(Transform parent, string name, out GameObject root, out TMP_Text text,
            Vector2 anchor, Vector2 anchoredPosition, Vector2 size, float fontSize)
        {
            root = new GameObject(name, typeof(RectTransform), typeof(Image));
            root.transform.SetParent(parent, false);

            RectTransform rootRect = (RectTransform)root.transform;
            rootRect.anchorMin = anchor;
            rootRect.anchorMax = anchor;
            rootRect.pivot = new Vector2(anchor.x, 1f);
            rootRect.anchoredPosition = anchoredPosition;
            rootRect.sizeDelta = size;

            Image plate = root.GetComponent<Image>();
            plate.color = new Color(0f, 0f, 0f, 0.4f);
            plate.raycastTarget = false;

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(root.transform, false);

            RectTransform textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(16f, 4f);
            textRect.offsetMax = new Vector2(-16f, -4f);

            TextMeshProUGUI tmp = textObject.GetComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.color = Color.white;
            tmp.alignment = anchor.x > 0.4f && anchor.x < 0.6f ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
            tmp.text = name;
            text = tmp;
        }

        private static Transform CreateMarker()
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "Tutorial_Marker";
            Undo.RegisterCreatedObjectUndo(marker, "Create Tutorial Marker");

            Collider collider = marker.GetComponent<Collider>();

            if (collider != null)
            {
                Object.DestroyImmediate(collider);
            }

            marker.transform.localScale = new Vector3(3f, 0.05f, 3f);

            // 미니맵에 목표 표식으로도 보이게 한다. TutorialFlow가 이 오브젝트를 켜고 끄므로 이동 단계 동안만 보인다.
            MinimapMarker minimapMarker = Undo.AddComponent<MinimapMarker>(marker);
            minimapMarker.SetKind(MinimapMarkerKind.Objective);

            marker.SetActive(false);

            return marker.transform;
        }

        private static Transform CreateMovePoint()
        {
            GameObject point = new GameObject("Tutorial_Point_Move");
            Undo.RegisterCreatedObjectUndo(point, "Create Tutorial Point");

            Vector3 position = Vector3.zero;
            bool found = false;

            foreach (MonoBehaviour behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour is IPartyMember member && member.Transform != null)
                {
                    position = member.Transform.position + member.Transform.forward * PointDistance;
                    found = true;

                    break;
                }
            }

            if (!found)
            {
                Debug.LogWarning("[Tutorial] 플레이어를 찾지 못해 이동 지점을 원점에 뒀습니다. 직접 옮겨 주세요.");
            }
            else if (Physics.Raycast(position + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            {
                position = hit.point;
            }

            point.transform.position = position;

            return point.transform;
        }
    }
}
