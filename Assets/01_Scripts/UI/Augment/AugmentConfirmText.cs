using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// 확인창 문구(confirm_description)의 {식}을 지금 플레이어 수치로 계산해 채운다.
//   쓸 수 있는 이름: value(증강 수치), CurrentHealth, MaxHealth, AtkDamage(일반공격 피해 배율 %), SkillDamage(스킬 피해 배율 %), ElementGain(속성 누적치 배율 %)
//   식: 숫자, 이름, + - * /, 괄호, min(a, b), max(a, b)
// 체력은 캐릭터마다 다르므로 A·B 한 줄씩 보여 준다. 피해 배율은 두 캐릭터가 같아 줄이 같으면 한 줄로 합친다.
public static class AugmentConfirmText
{
    public static string Build(AugmentOffer offer)
    {
        string template = offer.Data.ConfirmDescriptionTemplate;
        if (string.IsNullOrWhiteSpace(template)) return "";
        template = template.Replace("\\n", "\n").TrimEnd();

        var lines = new List<(string who, string text)>();
        var a = UnityEngine.Object.FindFirstObjectByType<PlayerAHealth>(FindObjectsInactive.Include);
        var b = UnityEngine.Object.FindFirstObjectByType<PlayerBHealth>(FindObjectsInactive.Include);
        if (a != null) lines.Add(("A", Fill(template, Values(offer.Value, a.Current, a.Max))));
        if (b != null) lines.Add(("B", Fill(template, Values(offer.Value, b.Current, b.Max))));
        if (lines.Count == 0) return Fill(template, Values(offer.Value, 0f, 0f));

        bool same = lines.TrueForAll(l => l.text == lines[0].text);
        if (same) return lines[0].text;

        var sb = new StringBuilder();
        foreach (var (who, text) in lines)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(who).Append(" | ").Append(text);
        }
        return sb.ToString();
    }

    private static Dictionary<string, float> Values(float value, float current, float max) => new()
    {
        ["value"] = value,
        ["CurrentHealth"] = current,
        ["MaxHealth"] = max,
        ["AtkDamage"] = 100f * CommonStatManager.Apply(CommonStat.AttackPower, CommonStatManager.Apply(CommonStat.BasicAttackPower, 1f)),
        ["SkillDamage"] = 100f * CommonStatManager.Apply(CommonStat.AttackPower, CommonStatManager.Apply(CommonStat.SkillPower, 1f)),
        ["ElementGain"] = 100f * CommonStatManager.Apply(CommonStat.ElementGain, 1f),
    };

    // 템플릿의 {식}마다 계산 결과로 바꾼다. 피해 배율이 들어간 식은 뒤에 %를 붙인다
    public static string Fill(string template, Dictionary<string, float> vars)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < template.Length)
        {
            int open = template.IndexOf('{', i);
            int close = open < 0 ? -1 : template.IndexOf('}', open);
            if (close < 0) { sb.Append(template, i, template.Length - i); break; }

            sb.Append(template, i, open - i);
            string expr = template.Substring(open + 1, close - open - 1);
            try
            {
                float result = new Parser(expr, vars).Parse();
                sb.Append(MathF.Round(result, 1).ToString("0.#", CultureInfo.InvariantCulture));
                if (expr.Contains("AtkDamage") || expr.Contains("SkillDamage") || expr.Contains("ElementGain")) sb.Append('%');
            }
            catch (FormatException e)
            {
                Debug.LogWarning($"[Augment] 확인 문구 계산 실패: {{{expr}}} ({e.Message})");
                sb.Append('{').Append(expr).Append('}');
            }
            i = close + 1;
        }
        return sb.ToString();
    }

    // 사칙연산 + 괄호 + min/max만 아는 작은 계산기
    private sealed class Parser
    {
        private readonly string _s;
        private readonly Dictionary<string, float> _vars;
        private int _p;

        public Parser(string s, Dictionary<string, float> vars) { _s = s; _vars = vars; }

        public float Parse()
        {
            float v = Sum();
            Skip();
            if (_p != _s.Length) throw new FormatException($"'{_s[_p]}' 을(를) 읽을 수 없음");
            return v;
        }

        private float Sum()
        {
            float v = Product();
            while (true)
            {
                if (Eat('+')) v += Product();
                else if (Eat('-')) v -= Product();
                else return v;
            }
        }

        private float Product()
        {
            float v = Unary();
            while (true)
            {
                if (Eat('*')) v *= Unary();
                else if (Eat('/')) v /= Unary();
                else return v;
            }
        }

        private float Unary() => Eat('-') ? -Unary() : Atom();

        private float Atom()
        {
            Skip();
            if (Eat('('))
            {
                float v = Sum();
                Expect(')');
                return v;
            }

            int start = _p;
            if (_p < _s.Length && (char.IsDigit(_s[_p]) || _s[_p] == '.'))
            {
                while (_p < _s.Length && (char.IsDigit(_s[_p]) || _s[_p] == '.')) _p++;
                return float.Parse(_s.Substring(start, _p - start), CultureInfo.InvariantCulture);
            }

            while (_p < _s.Length && (char.IsLetterOrDigit(_s[_p]) || _s[_p] == '_')) _p++;
            string name = _s.Substring(start, _p - start);
            if (name.Length == 0) throw new FormatException("값이 필요함");

            if (name == "min" || name == "max")
            {
                Expect('(');
                float x = Sum();
                Expect(',');
                float y = Sum();
                Expect(')');
                return name == "min" ? MathF.Min(x, y) : MathF.Max(x, y);
            }

            if (_vars.TryGetValue(name, out float value)) return value;
            throw new FormatException($"모르는 이름 {name}");
        }

        private void Skip() { while (_p < _s.Length && char.IsWhiteSpace(_s[_p])) _p++; }

        private bool Eat(char c)
        {
            Skip();
            if (_p < _s.Length && _s[_p] == c) { _p++; return true; }
            return false;
        }

        private void Expect(char c) { if (!Eat(c)) throw new FormatException($"'{c}' 가 필요함"); }
    }
}
