using UnityEngine;

namespace Racing.Track
{
    /// <summary>
    /// The level crossing and its train. The train runs on race time: it reaches the road
    /// every period seconds, lights and bells warn a few seconds before, and it takes a few
    /// seconds to pass. Anything it hits is wrecked (the car's damage component checks for
    /// <see cref="TrainCar"/>).
    /// </summary>
    public sealed class TrainCrossing : MonoBehaviour
    {
        [Tooltip("Moves along the rails; kinematic rigidbody with the wagons' colliders.")]
        public Rigidbody train;

        public Transform railStart;
        public Transform railEnd;

        [Tooltip("Where the rails cross the road.")]
        public Transform crossing;

        public Renderer[] lamps;
        public Transform[] barriers;
        public AudioSource bell;

        [Tooltip("On the train: sounds once as it comes out of the tunnel.")]
        public AudioSource horn;

        [Min(1f)] public float trainLength = 110f;
        [Min(1f)] public float speed = 22f;

        [Tooltip("Race seconds when the first train reaches the road.")]
        public float firstPass = 38f;

        public float period = 97f;
        public float warning = 5f;

        /// <summary>Race time, set by the race. Negative before the start: no trains.</summary>
        public float Clock { get; set; } = -1f;

        public float PassSeconds => (trainLength + 16f) / speed;

        [Tooltip("Lit and dark lamp materials; the lamps alternate while the warning is on.")]
        public Material lampOn;
        public Material lampOff;

        bool lampsLit;

        public void SetLampMaterials(Material on, Material off)
        {
            lampOn = on;
            lampOff = off;
        }

        /// <summary>Race time the next train reaches the road, after a given time.</summary>
        public float NextPass(float time)
        {
            if (time < firstPass)
                return firstPass;
            float k = Mathf.Ceil((time - firstPass - PassSeconds - 1f) / period);
            return firstPass + Mathf.Max(0f, k) * period;
        }

        /// <summary>True when a car reaching the road at this race time could meet the train.</summary>
        public bool IsBlocked(float time)
        {
            if (time < 0f)
                return false;
            float pass = NextPass(time);
            return time > pass - 2.5f && time < pass + PassSeconds + 1f;
        }

        /// <summary>Warning lights are on: the train is close or passing.</summary>
        public bool Warning
        {
            get
            {
                if (Clock < 0f)
                    return false;
                float pass = NextPass(Clock);
                return Clock > pass - warning && Clock < pass + PassSeconds;
            }
        }

        void FixedUpdate()
        {
            if (train == null || railStart == null || railEnd == null || crossing == null)
                return;

            Vector3 from = railStart.position;
            Vector3 along = (railEnd.position - from).normalized;
            float crossingAt = Vector3.Dot(crossing.position - from, along);
            float total = Vector3.Distance(from, railEnd.position);

            bool running = false;
            float front = -1000f;
            if (Clock >= 0f)
            {
                float pass = NextPass(Clock);
                front = crossingAt + (Clock - pass) * speed;
                running = front > 0f && front - trainLength < total;
            }

            if (running)
            {
                if (!train.gameObject.activeSelf)
                {
                    train.gameObject.SetActive(true);
                    if (horn != null)
                        horn.Play();
                }
                train.MovePosition(from + along * front);
            }
            else if (train.gameObject.activeSelf)
            {
                train.gameObject.SetActive(false);
                train.position = from;
            }
        }

        void Update()
        {
            bool warn = Warning;
            bool blink = warn && Mathf.Repeat(Time.time, 0.8f) < 0.4f;
            if (lamps != null && lampOn != null && lampsLit != blink)
            {
                lampsLit = blink;
                for (int i = 0; i < lamps.Length; i++)
                {
                    bool on = (i % 2 == 0) == blink && warn;
                    lamps[i].sharedMaterial = on ? lampOn : lampOff;
                }
            }

            if (barriers != null)
            {
                foreach (var barrier in barriers)
                {
                    if (barrier == null) continue;
                    float target = warn ? 0f : 80f;
                    var euler = barrier.localEulerAngles;
                    float current = Mathf.DeltaAngle(0f, euler.z);
                    euler.z = Mathf.MoveTowards(current, target, 60f * Time.deltaTime);
                    barrier.localEulerAngles = euler;
                }
            }

            if (bell != null)
            {
                if (warn && !bell.isPlaying) bell.Play();
                else if (!warn && bell.isPlaying) bell.Stop();
            }
        }
    }
}
