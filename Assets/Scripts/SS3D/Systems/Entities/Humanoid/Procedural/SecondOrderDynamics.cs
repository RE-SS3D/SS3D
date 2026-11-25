using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Shape of a <see cref="SecondOrderFloat"/> or <see cref="SecondOrderVector"/> response.
    /// </summary>
    [Serializable]
    public struct SpringShape
    {
        [Tooltip("Natural frequency, Hz: how fast the value follows its target.")]
        public float Frequency;
        [Tooltip("Below 1 overshoots and wobbles before settling; 1 settles without overshoot; above 1 creeps in.")]
        public float Damping;
        [Tooltip("0 eases into a change, 1 follows it immediately, above 1 overshoots it, below 0 anticipates it. "
            + "2 follows a steadily moving target with no lag, so only changes of speed show.")]
        public float Response;

        public SpringShape(float frequency, float damping, float response)
        {
            Frequency = frequency;
            Damping = damping;
            Response = response;
        }

        internal void Constants(out float k1, out float k2, out float k3)
        {
            float frequency = Mathf.Max(0.01f, Frequency);
            float omega = 2f * Mathf.PI * frequency;
            k1 = Damping / (Mathf.PI * frequency);
            k2 = 1f / (omega * omega);
            k3 = Response * Damping / omega;
        }

        /// <summary>k2 raised as far as the frame time needs so a long frame cannot blow the value up.</summary>
        internal static float StableK2(float k1, float k2, float dt)
        {
            return Mathf.Max(k2, Mathf.Max((dt * dt * 0.5f) + (dt * k1 * 0.5f), dt * k1));
        }
    }

    /// <summary>
    /// A value that follows its input like a mass on a spring: it can lag, overshoot and settle, which gives procedural
    /// motion weight and follow-through. Semi-implicit Euler with a frame-time-stabilised stiffness.
    /// </summary>
    public struct SecondOrderFloat
    {
        private float _previousInput;
        private float _velocity;
        private bool _initialized;

        public float Value { get; private set; }

        public void Reset(float value)
        {
            Value = value;
            _previousInput = value;
            _velocity = 0f;
            _initialized = true;
        }

        public float Update(float input, float dt, SpringShape shape)
        {
            if (!_initialized)
            {
                Reset(input);
            }

            if (dt <= 0f)
            {
                return Value;
            }

            shape.Constants(out float k1, out float k2, out float k3);
            float inputVelocity = (input - _previousInput) / dt;
            _previousInput = input;
            float stableK2 = SpringShape.StableK2(k1, k2, dt);
            Value += dt * _velocity;
            _velocity += dt * (input + (k3 * inputVelocity) - Value - (k1 * _velocity)) / stableK2;
            return Value;
        }
    }

    /// <summary>The <see cref="SecondOrderFloat"/> response on all three axes.</summary>
    public struct SecondOrderVector
    {
        private Vector3 _previousInput;
        private Vector3 _velocity;
        private bool _initialized;

        public Vector3 Value { get; private set; }

        public void Reset(Vector3 value)
        {
            Value = value;
            _previousInput = value;
            _velocity = Vector3.zero;
            _initialized = true;
        }

        public Vector3 Update(Vector3 input, float dt, SpringShape shape)
        {
            if (!_initialized)
            {
                Reset(input);
            }

            if (dt <= 0f)
            {
                return Value;
            }

            shape.Constants(out float k1, out float k2, out float k3);
            Vector3 inputVelocity = (input - _previousInput) / dt;
            _previousInput = input;
            float stableK2 = SpringShape.StableK2(k1, k2, dt);
            Value += dt * _velocity;
            _velocity += dt * (input + (k3 * inputVelocity) - Value - (k1 * _velocity)) / stableK2;
            return Value;
        }
    }
}
