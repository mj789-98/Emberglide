using System.IO;
using Emberglide.Core;
using Emberglide.Dragon;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Generates the four <see cref="DragonStageData"/> assets from the GDD 6.1 table.
    /// Generated rather than hand-authored so the assets and the document cannot drift
    /// apart silently — if the table changes, regenerate.
    /// </summary>
    public static class DragonStageDataFactory
    {
        public const string StageDataFolder = "Assets/_Project/Data/Dragon";

        [MenuItem("Emberglide/Phase 1/Create Dragon Stage Data", priority = 10)]
        public static void CreateAll()
        {
            EnsureFolder(StageDataFolder);

            CreateStage(DragonStage.Hatchling, s =>
            {
                s.XpThreshold = 0;
                s.Breath = BreathElement.Ember;
                s.Scale = 1.0f; s.BodyLength = 2.0f; s.Wingspan = 2.8f; s.ColliderRadius = 0.6f;
                s.Cruise = 18f; s.Terminal = 45f; s.MinSpeed = 6f;
                s.Yaw = 120f; s.MaxBank = 65f; s.BankRate = 180f; s.MaxPitch = 70f; s.PitchRate = 110f;
                s.Sink = 3.0f; s.SoarEfficiency = 0.75f; s.FlapClimb = 7f; s.FlapImpulse = 9f;
                s.MaxStamina = 100f; s.FlapDrain = 34f; s.StaminaRegen = 12f;
                s.Walk = 2.2f; s.Run = 6f; s.GroundTurn = 160f;
                s.FireRange = 8f; s.FireCone = 22f; s.FireRegen = 10f; s.CarryMass = 25f; s.RoarRadius = 60f;
                s.MaxFire = 100f; s.FireCost = 30f; s.GrabRange = 3.5f; s.RoarCooldown = 3.0f; s.EchoRadius = 150f;
                s.Boom = 6f; s.StunSpeed = 22f; s.StunDuration = 1.4f; s.SafeLanding = 12f;
            });

            CreateStage(DragonStage.Juvenile, s =>
            {
                s.XpThreshold = 600;
                s.Breath = BreathElement.Frost;
                s.Scale = 1.9f; s.BodyLength = 3.8f; s.Wingspan = 5.3f; s.ColliderRadius = 1.1f;
                s.Cruise = 22f; s.Terminal = 55f; s.MinSpeed = 7f;
                s.Yaw = 85f; s.MaxBank = 60f; s.BankRate = 160f; s.MaxPitch = 68f; s.PitchRate = 100f;
                s.Sink = 3.2f; s.SoarEfficiency = 0.75f; s.FlapClimb = 8f; s.FlapImpulse = 10f;
                s.MaxStamina = 130f; s.FlapDrain = 32f; s.StaminaRegen = 13f;
                s.Walk = 3.0f; s.Run = 7.5f; s.GroundTurn = 130f;
                s.FireRange = 12f; s.FireCone = 24f; s.FireRegen = 11f; s.CarryMass = 120f; s.RoarRadius = 90f;
                s.MaxFire = 130f; s.FireCost = 30f; s.GrabRange = 5.5f; s.RoarCooldown = 2.8f; s.EchoRadius = 150f;
                s.Boom = 10f; s.StunSpeed = 26f; s.StunDuration = 1.5f; s.SafeLanding = 14f;
            });

            CreateStage(DragonStage.Adult, s =>
            {
                s.XpThreshold = 2400;
                s.Breath = BreathElement.Storm;
                s.Scale = 3.2f; s.BodyLength = 6.4f; s.Wingspan = 9.0f; s.ColliderRadius = 1.9f;
                s.Cruise = 27f; s.Terminal = 65f; s.MinSpeed = 8f;
                s.Yaw = 55f; s.MaxBank = 55f; s.BankRate = 140f; s.MaxPitch = 64f; s.PitchRate = 88f;
                s.Sink = 3.5f; s.SoarEfficiency = 0.76f; s.FlapClimb = 9f; s.FlapImpulse = 11f;
                s.MaxStamina = 165f; s.FlapDrain = 30f; s.StaminaRegen = 14f;
                s.Walk = 3.8f; s.Run = 9f; s.GroundTurn = 100f;
                s.FireRange = 18f; s.FireCone = 28f; s.FireRegen = 12f; s.CarryMass = 500f; s.RoarRadius = 130f;
                s.MaxFire = 165f; s.FireCost = 30f; s.GrabRange = 8.5f; s.RoarCooldown = 2.6f; s.EchoRadius = 150f;
                s.Boom = 16f; s.StunSpeed = 30f; s.StunDuration = 1.6f; s.SafeLanding = 17f;
            });

            CreateStage(DragonStage.Ancient, s =>
            {
                s.XpThreshold = 7000;
                // Ancient grants no new element; it carries the highest already unlocked.
                s.Breath = BreathElement.Storm;
                s.Scale = 5.0f; s.BodyLength = 10.0f; s.Wingspan = 14.0f; s.ColliderRadius = 3.0f;
                s.Cruise = 32f; s.Terminal = 75f; s.MinSpeed = 9f;
                s.Yaw = 35f; s.MaxBank = 50f; s.BankRate = 120f; s.MaxPitch = 60f; s.PitchRate = 76f;
                s.Sink = 3.8f; s.SoarEfficiency = 0.78f; s.FlapClimb = 10f; s.FlapImpulse = 12f;
                s.MaxStamina = 200f; s.FlapDrain = 28f; s.StaminaRegen = 15f;
                s.Walk = 4.5f; s.Run = 11f; s.GroundTurn = 75f;
                s.FireRange = 26f; s.FireCone = 32f; s.FireRegen = 14f; s.CarryMass = 2000f; s.RoarRadius = 180f;
                s.MaxFire = 200f; s.FireCost = 30f; s.GrabRange = 13f; s.RoarCooldown = 2.4f; s.EchoRadius = 150f;
                s.Boom = 24f; s.StunSpeed = 34f; s.StunDuration = 1.8f; s.SafeLanding = 20f;
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Emberglide: wrote 4 DragonStageData assets to {StageDataFolder}.");
        }

        public static DragonStageData Load(DragonStage stage)
        {
            string path = $"{StageDataFolder}/DragonStage_{stage}.asset";
            return AssetDatabase.LoadAssetAtPath<DragonStageData>(path);
        }

        private static void CreateStage(DragonStage stage, System.Action<StageValues> configure)
        {
            var values = new StageValues();
            configure(values);

            string path = $"{StageDataFolder}/DragonStage_{stage}.asset";
            DragonStageData asset = AssetDatabase.LoadAssetAtPath<DragonStageData>(path);
            bool isNew = asset == null;

            if (isNew)
            {
                asset = ScriptableObject.CreateInstance<DragonStageData>();
                AssetDatabase.CreateAsset(asset, path);
            }

            var so = new SerializedObject(asset);
            so.FindProperty("_stage").enumValueIndex = (int)stage;
            so.FindProperty("_xpThreshold").intValue = values.XpThreshold;
            so.FindProperty("_unlockedBreath").enumValueIndex = (int)values.Breath;

            so.FindProperty("_scale").floatValue = values.Scale;
            so.FindProperty("_bodyLengthMetres").floatValue = values.BodyLength;
            so.FindProperty("_wingspanMetres").floatValue = values.Wingspan;
            so.FindProperty("_colliderRadius").floatValue = values.ColliderRadius;

            so.FindProperty("_cruiseSpeed").floatValue = values.Cruise;
            so.FindProperty("_diveTerminalSpeed").floatValue = values.Terminal;
            so.FindProperty("_minSpeed").floatValue = values.MinSpeed;

            so.FindProperty("_yawRateDegrees").floatValue = values.Yaw;
            so.FindProperty("_maxBankDegrees").floatValue = values.MaxBank;
            so.FindProperty("_bankRateDegrees").floatValue = values.BankRate;
            so.FindProperty("_maxPitchDegrees").floatValue = values.MaxPitch;
            so.FindProperty("_pitchRateDegrees").floatValue = values.PitchRate;

            so.FindProperty("_glideSinkRate").floatValue = values.Sink;
            so.FindProperty("_soarEfficiency").floatValue = values.SoarEfficiency;
            so.FindProperty("_flapClimbRate").floatValue = values.FlapClimb;
            so.FindProperty("_flapForwardImpulse").floatValue = values.FlapImpulse;

            so.FindProperty("_maxStamina").floatValue = values.MaxStamina;
            so.FindProperty("_flapStaminaPerSecond").floatValue = values.FlapDrain;
            so.FindProperty("_staminaRegenPerSecond").floatValue = values.StaminaRegen;

            so.FindProperty("_walkSpeed").floatValue = values.Walk;
            so.FindProperty("_runSpeed").floatValue = values.Run;
            so.FindProperty("_groundTurnRateDegrees").floatValue = values.GroundTurn;

            so.FindProperty("_fireRange").floatValue = values.FireRange;
            so.FindProperty("_fireConeDegrees").floatValue = values.FireCone;
            so.FindProperty("_maxFire").floatValue = values.MaxFire;
            so.FindProperty("_fireCostPerSecond").floatValue = values.FireCost;
            so.FindProperty("_fireRegenPerSecond").floatValue = values.FireRegen;
            so.FindProperty("_grabRangeMetres").floatValue = values.GrabRange;
            so.FindProperty("_maxCarryMassKg").floatValue = values.CarryMass;
            so.FindProperty("_roarRadius").floatValue = values.RoarRadius;
            so.FindProperty("_roarCooldownSeconds").floatValue = values.RoarCooldown;
            so.FindProperty("_echoHintRadius").floatValue = values.EchoRadius;

            so.FindProperty("_cameraBoomLength").floatValue = values.Boom;

            so.FindProperty("_stunImpactSpeed").floatValue = values.StunSpeed;
            so.FindProperty("_stunDuration").floatValue = values.StunDuration;
            so.FindProperty("_safeLandingSpeed").floatValue = values.SafeLanding;

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        internal static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);

            if (!string.IsNullOrEmpty(parent))
            {
                EnsureFolder(parent);
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }

        /// <summary>Plain value bag so the table above reads like the GDD table it mirrors.</summary>
        private sealed class StageValues
        {
            public int XpThreshold;
            public BreathElement Breath;
            public float Scale, BodyLength, Wingspan, ColliderRadius;
            public float Cruise, Terminal, MinSpeed;
            public float Yaw, MaxBank, BankRate, MaxPitch, PitchRate;
            public float Sink, SoarEfficiency, FlapClimb, FlapImpulse;
            public float MaxStamina, FlapDrain, StaminaRegen;
            public float Walk, Run, GroundTurn;
            public float FireRange, FireCone, FireRegen, CarryMass, RoarRadius;
            public float MaxFire, FireCost, GrabRange, RoarCooldown, EchoRadius;
            public float Boom;
            public float StunSpeed, StunDuration, SafeLanding;
        }
    }
}
