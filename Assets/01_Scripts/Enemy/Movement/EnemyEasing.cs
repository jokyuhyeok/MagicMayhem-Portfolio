using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 적 스크립트가 함께 쓰는 이징 함수. 0~1의 진행도를 받아 0~1(넘쳤다 돌아오는 함수는 1을 잠깐 넘는다)을 돌려준다.
    /// 판정 이동에 쓰므로 외부 연출 에셋(Feel 등)에 기대지 않는다.
    /// </summary>
    public static class EnemyEasing
    {
        // 처음에 느리고 점점 빨라진다
        public static float InQuad(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x;
        }

        public static float InCubic(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * x;
        }

        public static float InQuart(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * x * x;
        }

        // 거의 멈춰 있다가 끝에서 폭발적으로 빨라진다
        public static float InExpo(float x)
        {
            x = Mathf.Clamp01(x);
            return x <= 0f ? 0f : Mathf.Pow(2f, 10f * x - 10f);
        }

        // 처음에 빠르고 끝으로 갈수록 느려진다. f(x) = 1 - (1 - x)^3
        public static float OutCubic(float x)
        {
            float inverse = 1f - Mathf.Clamp01(x);
            return 1f - inverse * inverse * inverse;
        }

        public static float OutExpo(float x)
        {
            x = Mathf.Clamp01(x);
            return x >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * x);
        }

        // 느리게 시작해 빨라졌다가 다시 느려진다
        public static float InOutCubic(float x)
        {
            x = Mathf.Clamp01(x);
            return x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) / 2f;
        }

        public static float InOutSine(float x)
        {
            x = Mathf.Clamp01(x);
            return -(Mathf.Cos(Mathf.PI * x) - 1f) / 2f;
        }

        // 목표를 살짝 넘었다가 돌아온다
        public static float OutBack(float x)
        {
            const float Overshoot = 1.70158f;
            const float OvershootPlusOne = Overshoot + 1f;
            float t = Mathf.Clamp01(x) - 1f;
            return 1f + OvershootPlusOne * t * t * t + Overshoot * t * t;
        }

        // 지수(1 이상)로 가속 강도를 정한다. 1이면 직선, 클수록 처음에 느리고 끝에 급해진다. 회차마다 점점 급해지는 돌진에 쓴다
        public static float InPower(float x, float power)
        {
            return Mathf.Pow(Mathf.Clamp01(x), Mathf.Max(1f, power));
        }
    }
}
