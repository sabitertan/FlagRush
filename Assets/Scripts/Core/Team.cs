using UnityEngine;

namespace FlagRush
{
    public enum Team { Red = 0, Blue = 1 }

    public static class TeamUtil
    {
        public static Team Other(this Team t) => t == Team.Red ? Team.Blue : Team.Red;

        public static Color Main(this Team t) =>
            t == Team.Red ? new Color(0.93f, 0.27f, 0.27f) : new Color(0.26f, 0.52f, 0.98f);

        public static Color Light(this Team t) =>
            t == Team.Red ? new Color(1f, 0.66f, 0.58f) : new Color(0.62f, 0.82f, 1f);

        public static Color Dark(this Team t) =>
            t == Team.Red ? new Color(0.42f, 0.09f, 0.11f) : new Color(0.09f, 0.19f, 0.46f);

        public static string Label(this Team t) => t == Team.Red ? "RED" : "BLUE";
    }

    public static class MathUtil
    {
        public static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        public static Vector2 RotateTowards(Vector2 from, Vector2 to, float maxDegrees)
        {
            float angle = Vector2.SignedAngle(from, to);
            float step = Mathf.Clamp(angle, -maxDegrees, maxDegrees);
            return Rotate(from, step).normalized;
        }
    }
}
