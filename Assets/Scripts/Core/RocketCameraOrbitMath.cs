using UnityEngine;

namespace TikTokBattleChaos.Core
{
    /// <summary>
    /// Pure mathematical helpers for 1st-person seat look-around (ChestPov) and
    /// 360-degree spherical table orbit + zoom across 2..10 player tables.
    /// </summary>
    public static class RocketCameraOrbitMath
    {
        public const float ChestMaxYaw = 75f;
        public const float ChestMinPitch = -28f;
        public const float ChestMaxPitch = 24f;
        public const float OrbitMinElevation = 14f;
        public const float OrbitMaxElevation = 82f;
        public const float MinFloorClearanceY = 1.15f;

        /// <summary>Wraps any angle in degrees into [-180, 180].</summary>
        public static float WrapAngle180(float deg)
        {
            deg %= 360f;
            if (deg > 180f) deg -= 360f;
            if (deg < -180f) deg += 360f;
            return deg;
        }

        /// <summary>
        /// Applies manual yaw/pitch/zoom offsets to a base camera preset.
        /// - First-person (<paramref name="isFirstPerson"/> = true): keeps camera planted at seat, rotates gaze within safe bounds, zooms FOV.
        /// - Orbit (<paramref name="isFirstPerson"/> = false): orbits 360 degrees spherically around <paramref name="baseLookTarget"/> and scales distance.
        /// </summary>
        public static void ApplyManualOrbit(
            Vector3 basePos,
            Vector3 baseLookTarget,
            float baseFov,
            bool isFirstPerson,
            ref float yawOffsetDeg,
            ref float pitchOffsetDeg,
            ref float zoomOffset,
            out Vector3 outPos,
            out Quaternion outRot,
            out float outFov)
        {
            zoomOffset = Mathf.Clamp(zoomOffset, -14f, 14f);

            if (isFirstPerson)
            {
                yawOffsetDeg = Mathf.Clamp(yawOffsetDeg, -ChestMaxYaw, ChestMaxYaw);
                pitchOffsetDeg = Mathf.Clamp(pitchOffsetDeg, ChestMinPitch, ChestMaxPitch);

                Vector3 baseDir = (baseLookTarget - basePos).normalized;
                Quaternion baseRot = baseDir.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(baseDir, Vector3.up)
                    : Quaternion.identity;

                outPos = basePos;
                outRot = Quaternion.AngleAxis(yawOffsetDeg, Vector3.up) * baseRot * Quaternion.AngleAxis(pitchOffsetDeg, Vector3.right);
                outFov = Mathf.Clamp(baseFov + zoomOffset, 42f, 82f);
                return;
            }

            yawOffsetDeg = WrapAngle180(yawOffsetDeg);
            Vector3 offset = basePos - baseLookTarget;
            float baseRadius = Mathf.Max(1.5f, offset.magnitude);
            float baseHoriz = Mathf.Max(0.01f, new Vector2(offset.x, offset.z).magnitude);
            float baseElevDeg = Mathf.Atan2(offset.y, baseHoriz) * Mathf.Rad2Deg;
            float baseAzimDeg = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;

            float elevDeg = Mathf.Clamp(baseElevDeg + pitchOffsetDeg, OrbitMinElevation, OrbitMaxElevation);
            pitchOffsetDeg = elevDeg - baseElevDeg;

            float zoomScale = Mathf.Clamp(1f + zoomOffset * 0.026f, 0.66f, 1.38f);
            float radius = baseRadius * zoomScale;
            float elevRad = elevDeg * Mathf.Deg2Rad;
            float azimRad = (baseAzimDeg + yawOffsetDeg) * Mathf.Deg2Rad;
            float horiz = Mathf.Cos(elevRad) * radius;

            outPos = baseLookTarget + new Vector3(
                Mathf.Sin(azimRad) * horiz,
                Mathf.Sin(elevRad) * radius,
                Mathf.Cos(azimRad) * horiz);
            if (outPos.y < MinFloorClearanceY) outPos.y = MinFloorClearanceY;

            Vector3 dir = baseLookTarget - outPos;
            outRot = dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : Quaternion.identity;
            outFov = baseFov;
        }
    }
}
