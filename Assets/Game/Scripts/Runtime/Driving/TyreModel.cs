using UnityEngine;

namespace Racing.Driving
{
    /// <summary>
    /// Combined-slip tyre. Slip angle and slip ratio are each divided by their peak value, and
    /// the force follows the direction of that combined slip. A wheel that spins or locks spends
    /// its grip lengthwise and has little left sideways: power oversteer and handbrake turns
    /// come out of this, nothing is scripted.
    /// </summary>
    /// <remarks>
    /// Only the peak and the fall-off are read from the grip curves. The rise to the peak is a
    /// fixed parabola with a steep start, so the car responds right around straight ahead even
    /// if a curve's first key ends up with a flat tangent in the Inspector.
    /// </remarks>
    public sealed class TyreModel
    {
        const int PeakSamples = 256;

        readonly AnimationCurve lateral;
        readonly AnimationCurve longitudinal;
        readonly float lateralEnd;
        readonly float longitudinalEnd;

        /// <summary>Slip angle in degrees where lateral grip peaks.</summary>
        public float PeakSlipAngle { get; }

        /// <summary>Slip ratio where longitudinal grip peaks.</summary>
        public float PeakSlipRatio { get; }

        public float PeakLateralGrip { get; }
        public float PeakLongitudinalGrip { get; }

        public TyreModel(AnimationCurve lateralGrip, AnimationCurve longitudinalGrip)
        {
            lateral = lateralGrip;
            longitudinal = longitudinalGrip;
            lateralEnd = LastKeyTime(lateral);
            longitudinalEnd = LastKeyTime(longitudinal);

            (PeakSlipAngle, PeakLateralGrip) = FindPeak(lateral, lateralEnd);
            (PeakSlipRatio, PeakLongitudinalGrip) = FindPeak(longitudinal, longitudinalEnd);
        }

        /// <summary>True when both curves have a positive peak at a positive slip.</summary>
        public bool IsUsable =>
            PeakSlipAngle > 0f && PeakSlipRatio > 0f && PeakLateralGrip > 0f && PeakLongitudinalGrip > 0f;

        /// <summary>
        /// Grip coefficients in the wheel's frame, per newton of load.
        /// </summary>
        /// <param name="slipAngle">Degrees, positive when the contact patch slides to the wheel's right.</param>
        /// <param name="slipRatio">Positive when the wheel turns faster than the ground passes (wheelspin), -1 when locked.</param>
        /// <returns>x: sideways force toward the wheel's right. y: force along the wheel's forward.</returns>
        public Vector2 Evaluate(float slipAngle, float slipRatio)
        {
            float angle = slipAngle / PeakSlipAngle;
            float ratio = slipRatio / PeakSlipRatio;
            float combined = Mathf.Sqrt(angle * angle + ratio * ratio);
            if (combined < 1e-6f)
                return Vector2.zero;

            float lateralGrip = Grip(lateral, combined, PeakSlipAngle, PeakLateralGrip, lateralEnd);
            float longitudinalGrip = Grip(longitudinal, combined, PeakSlipRatio, PeakLongitudinalGrip, longitudinalEnd);

            return new Vector2(
                -lateralGrip * angle / combined,
                longitudinalGrip * ratio / combined);
        }

        static float Grip(AnimationCurve curve, float combined, float peakSlip, float peakGrip, float end)
        {
            if (combined < 1f)
                return peakGrip * combined * (2f - combined);

            return Mathf.Max(0f, curve.Evaluate(Mathf.Min(combined * peakSlip, end)));
        }

        static float LastKeyTime(AnimationCurve curve) =>
            curve != null && curve.length > 0 ? curve[curve.length - 1].time : 0f;

        static (float slip, float grip) FindPeak(AnimationCurve curve, float end)
        {
            if (curve == null || curve.length < 2 || end <= 0f)
                return (0f, 0f);

            float start = Mathf.Max(0f, curve[0].time);
            float bestSlip = 0f;
            float bestGrip = float.MinValue;

            void Consider(float slip)
            {
                if (slip <= 0f)
                    return;
                float grip = curve.Evaluate(slip);
                if (grip > bestGrip)
                {
                    bestGrip = grip;
                    bestSlip = slip;
                }
            }

            // Keys first: a peak usually sits exactly on one. Samples catch a peak between keys.
            for (int i = 0; i < curve.length; i++)
                Consider(curve[i].time);
            for (int i = 1; i <= PeakSamples; i++)
                Consider(Mathf.Lerp(start, end, i / (float)PeakSamples));

            return (bestSlip, Mathf.Max(0f, bestGrip));
        }
    }
}
