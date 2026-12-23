using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Zero-allocation fully-implicit Second-Order Dynamics solver (t3ssel8r method).
    /// f = natural frequency (Hz, responsiveness), z = damping (&lt;1 bouncy overshoot, 1 crisp, &gt;1 heavy),
    /// r = initial response (0 smooth start, 1 immediate, &gt;1 anticipation/kick).
    /// </summary>
    public struct SecondOrderDynamicsFloat
    {
        private float _xp;
        private float _y;
        private float _yd;
        private float _k1;
        private float _k2;
        private float _k3;
        private float _w;
        private float _z;
        private float _d;
        private bool _initialized;

        public float Value => _y;
        public float Velocity => _yd;

        public SecondOrderDynamicsFloat(float f, float z, float r, float x0 = 0f)
        {
            _xp = x0;
            _y = x0;
            _yd = 0f;
            _k1 = _k2 = _k3 = _w = _z = _d = 0f;
            _initialized = false;
            Configure(f, z, r);
            Reset(x0);
        }

        public void Configure(float f, float z, float r)
        {
            f = Mathf.Max(0.05f, f);
            _w = 2f * Mathf.PI * f;
            _z = Mathf.Max(0f, z);
            _d = _w * Mathf.Sqrt(Mathf.Abs(_z * _z - 1f));
            _k1 = _z / (Mathf.PI * f);
            _k2 = 1f / (_w * _w);
            _k3 = r * _z / _w;
        }

        public void Reset(float x0)
        {
            _xp = x0;
            _y = x0;
            _yd = 0f;
            _initialized = true;
        }

        public void AddImpulse(float deltaVelocity)
        {
            _yd += deltaVelocity;
        }

        public float Update(float dt, float x)
        {
            if (!_initialized || _w <= 0.0001f || float.IsNaN(_y) || float.IsInfinity(_y) || float.IsNaN(_yd) || float.IsInfinity(_yd))
            {
                if (_w <= 0.0001f) Configure(4f, 0.75f, 0.5f);
                Reset(x);
                return _y;
            }
            if (dt <= 0.00001f) return _y;
            dt = Mathf.Min(dt, 0.1f);

            float xd = (x - _xp) / dt;
            _xp = x;

            float k1Stable;
            float k2Stable;
            if (_w * dt < _z)
            {
                k1Stable = _k1;
                k2Stable = Mathf.Max(_k2, Mathf.Max(dt * dt * 0.5f + dt * _k1 * 0.5f, dt * _k1));
            }
            else
            {
                float t1 = Mathf.Exp(-_z * _w * dt);
                float alpha = 2f * t1 * (_z <= 1f ? Mathf.Cos(dt * _d) : (float)System.Math.Cosh(dt * _d));
                float beta = t1 * t1;
                float denom = 1f + beta - alpha;
                if (Mathf.Abs(denom) < 1e-6f)
                {
                    Reset(x);
                    return _y;
                }
                float t2 = dt / denom;
                k1Stable = (1f - beta) * t2;
                k2Stable = dt * t2;
            }

            if (k2Stable <= 1e-6f || float.IsNaN(k2Stable) || float.IsInfinity(k2Stable))
            {
                Reset(x);
                return _y;
            }

            _y += dt * _yd;
            _yd += dt * (x + _k3 * xd - _y - k1Stable * _yd) / k2Stable;
            if (float.IsNaN(_y) || float.IsInfinity(_y) || float.IsNaN(_yd) || float.IsInfinity(_yd))
            {
                Reset(x);
            }
            return _y;
        }
    }

    /// <summary>
    /// Zero-allocation fully-implicit Second-Order Dynamics solver for Vector3 targets.
    /// </summary>
    public struct SecondOrderDynamicsVec3
    {
        private Vector3 _xp;
        private Vector3 _y;
        private Vector3 _yd;
        private float _k1;
        private float _k2;
        private float _k3;
        private float _w;
        private float _z;
        private float _d;
        private bool _initialized;

        public Vector3 Value => _y;
        public Vector3 Velocity => _yd;

        public SecondOrderDynamicsVec3(float f, float z, float r, Vector3 x0 = default)
        {
            _xp = x0;
            _y = x0;
            _yd = Vector3.zero;
            _k1 = _k2 = _k3 = _w = _z = _d = 0f;
            _initialized = false;
            Configure(f, z, r);
            Reset(x0);
        }

        public void Configure(float f, float z, float r)
        {
            f = Mathf.Max(0.05f, f);
            _w = 2f * Mathf.PI * f;
            _z = Mathf.Max(0f, z);
            _d = _w * Mathf.Sqrt(Mathf.Abs(_z * _z - 1f));
            _k1 = _z / (Mathf.PI * f);
            _k2 = 1f / (_w * _w);
            _k3 = r * _z / _w;
        }

        public void Reset(Vector3 x0)
        {
            _xp = x0;
            _y = x0;
            _yd = Vector3.zero;
            _initialized = true;
        }

        public void AddImpulse(Vector3 deltaVelocity)
        {
            _yd += deltaVelocity;
        }

        public Vector3 Update(float dt, Vector3 x)
        {
            if (!_initialized || _w <= 0.0001f || float.IsNaN(_y.x) || float.IsNaN(_y.y) || float.IsNaN(_y.z) || float.IsNaN(_yd.x))
            {
                if (_w <= 0.0001f) Configure(4f, 0.75f, 0.5f);
                Reset(x);
                return _y;
            }
            if (dt <= 0.00001f) return _y;
            dt = Mathf.Min(dt, 0.1f);

            Vector3 xd = (x - _xp) / dt;
            _xp = x;

            float k1Stable;
            float k2Stable;
            if (_w * dt < _z)
            {
                k1Stable = _k1;
                k2Stable = Mathf.Max(_k2, Mathf.Max(dt * dt * 0.5f + dt * _k1 * 0.5f, dt * _k1));
            }
            else
            {
                float t1 = Mathf.Exp(-_z * _w * dt);
                float alpha = 2f * t1 * (_z <= 1f ? Mathf.Cos(dt * _d) : (float)System.Math.Cosh(dt * _d));
                float beta = t1 * t1;
                float denom = 1f + beta - alpha;
                if (Mathf.Abs(denom) < 1e-6f)
                {
                    Reset(x);
                    return _y;
                }
                float t2 = dt / denom;
                k1Stable = (1f - beta) * t2;
                k2Stable = dt * t2;
            }

            if (k2Stable <= 1e-6f || float.IsNaN(k2Stable) || float.IsInfinity(k2Stable))
            {
                Reset(x);
                return _y;
            }

            _y += dt * _yd;
            _yd += dt * (x + _k3 * xd - _y - k1Stable * _yd) / k2Stable;
            if (float.IsNaN(_y.x) || float.IsNaN(_y.y) || float.IsNaN(_y.z) || float.IsInfinity(_y.x) || float.IsNaN(_yd.x))
            {
                Reset(x);
            }
            return _y;
        }
    }
}
