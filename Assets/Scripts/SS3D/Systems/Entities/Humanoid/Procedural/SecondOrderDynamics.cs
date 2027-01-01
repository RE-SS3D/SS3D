using System;
using SS3D.Systems.Shuttles;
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

        /// <summary>What it follows was moved by <paramref name="offset"/>, and it with it: no move to follow.</summary>
        public void Carry(float offset)
        {
            Value += offset;
            _previousInput += offset;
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

    /// <summary>
    /// A spring at rest that a jolt kicks (a shot's recoil): each kick adds speed, and the value rises, peaks and settles back
    /// to zero as a damped spring does, with no input to follow (<see cref="SpringShape.Response"/> is unused). Stepped exactly
    /// (the spring's closed-form motion over the frame), so it moves the same at any frame rate, and a kick that lands before
    /// the last one has settled adds to it.
    /// </summary>
    public struct SpringKick
    {
        // Within this of 1 the damping counts as critical (the closed forms divide by its distance from 1).
        private const float CriticalBand = 0.0001f;

        public float Value { get; private set; }

        public float Velocity { get; private set; }

        public void Reset()
        {
            Value = 0f;
            Velocity = 0f;
        }

        /// <summary>Adds <paramref name="speed"/> (value per second); <see cref="PeakPerSpeed"/> sizes it for a wanted peak.</summary>
        public void Kick(float speed)
        {
            Velocity += speed;
        }

        /// <summary>Moves the spring on by <paramref name="dt"/>, exactly.</summary>
        public float Step(float dt, SpringShape shape)
        {
            if (dt <= 0f)
            {
                return Value;
            }

            float omega = 2f * Mathf.PI * Mathf.Max(0.01f, shape.Frequency);
            float zeta = Mathf.Max(0f, shape.Damping);
            float x0 = Value;
            float v0 = Velocity;
            if (Mathf.Abs(zeta - 1f) < CriticalBand)
            {
                float decay = Mathf.Exp(-omega * dt);
                float b = v0 + (omega * x0);
                Value = decay * (x0 + (b * dt));
                Velocity = decay * (v0 - (omega * b * dt));
            }
            else if (zeta < 1f)
            {
                float a = zeta * omega;
                float wd = omega * Mathf.Sqrt(1f - (zeta * zeta));
                float decay = Mathf.Exp(-a * dt);
                float cos = Mathf.Cos(wd * dt);
                float sin = Mathf.Sin(wd * dt);
                Value = decay * ((x0 * cos) + ((v0 + (a * x0)) / wd * sin));
                Velocity = decay * ((v0 * cos) - (((a * v0) + (omega * omega * x0)) / wd * sin));
            }
            else
            {
                Roots(omega, zeta, out float r1, out float r2);
                float c2 = (v0 - (r1 * x0)) / (r2 - r1);
                float c1 = x0 - c2;
                float e1 = Mathf.Exp(r1 * dt);
                float e2 = Mathf.Exp(r2 * dt);
                Value = (c1 * e1) + (c2 * e2);
                Velocity = (r1 * c1 * e1) + (r2 * c2 * e2);
            }

            return Value;
        }

        /// <summary>How long after a kick from rest the value peaks, seconds.</summary>
        public static float PeakSeconds(SpringShape shape)
        {
            float omega = 2f * Mathf.PI * Mathf.Max(0.01f, shape.Frequency);
            float zeta = Mathf.Max(0f, shape.Damping);
            if (Mathf.Abs(zeta - 1f) < CriticalBand)
            {
                return 1f / omega;
            }

            if (zeta < 1f)
            {
                float wd = omega * Mathf.Sqrt(1f - (zeta * zeta));
                return Mathf.Atan2(wd, zeta * omega) / wd;
            }

            Roots(omega, zeta, out float r1, out float r2);
            return Mathf.Log(r2 / r1) / (r1 - r2);
        }

        /// <summary>The peak a kick of speed 1 from rest reaches: a kick of <c>peak / PeakPerSpeed</c> peaks at <c>peak</c>.</summary>
        public static float PeakPerSpeed(SpringShape shape)
        {
            SpringKick kick = default;
            kick.Kick(1f);
            return kick.Step(PeakSeconds(shape), shape);
        }

        // The overdamped spring's two decay rates (both negative, r1 the slower).
        private static void Roots(float omega, float zeta, out float r1, out float r2)
        {
            float spread = Mathf.Sqrt((zeta * zeta) - 1f);
            r1 = -omega * (zeta - spread);
            r2 = -omega * (zeta + spread);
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

        /// <summary>Swings the value, and the way it is moving, about <paramref name="pivot"/>.</summary>
        public void Turn(Quaternion turn, Vector3 pivot)
        {
            Value = pivot + (turn * (Value - pivot));
            _previousInput = pivot + (turn * (_previousInput - pivot));
            _velocity = turn * _velocity;
        }

        /// <summary>A value kept in the world, taken along by the moving grid it is on.</summary>
        internal void Carry(in GridShift shift)
        {
            Value = shift.Point(Value);
            _previousInput = shift.Point(_previousInput);
            _velocity = shift.Direction(_velocity);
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
