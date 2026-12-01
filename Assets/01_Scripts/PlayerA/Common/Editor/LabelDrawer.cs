using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(LabelAttribute))]
public class LabelDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var attr = (LabelAttribute)attribute;

        if (!IsVisible(property, attr))
            return;

        var content = new GUIContent(attr.Label, string.IsNullOrEmpty(attr.Tooltip) ? attr.Label : attr.Tooltip);

        EditorGUI.PropertyField(position, property, content, true);
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        if (!IsVisible(property, (LabelAttribute)attribute))
            return 0f;

        return EditorGUI.GetPropertyHeight(property, label, true);
    }

    // ShowIf로 지정한 같은 단계의 bool 필드가 꺼져 있으면 숨긴다 (이름 앞에 !가 있으면 켜져 있을 때 숨긴다).
    // 필드가 없거나 bool이 아니면 항상 보인다
    private static bool IsVisible(SerializedProperty property, LabelAttribute attr)
    {
        if (string.IsNullOrEmpty(attr.ShowIf))
            return true;

        bool negate = attr.ShowIf[0] == '!';
        string fieldName = negate ? attr.ShowIf.Substring(1) : attr.ShowIf;

        string path = property.propertyPath;
        int dot = path.LastIndexOf('.');
        string siblingPath = dot < 0 ? fieldName : path.Substring(0, dot + 1) + fieldName;
        SerializedProperty sibling = property.serializedObject.FindProperty(siblingPath);

        if (sibling == null || sibling.propertyType != SerializedPropertyType.Boolean)
            return true;

        return sibling.boolValue != negate;
    }
}
