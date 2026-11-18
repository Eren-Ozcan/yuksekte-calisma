using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Grey-box traffic (DESIGN 13.3). Two modes:
/// - Straight: cars enter at either end of one road and drive along its local x axis, in the right-hand lane for
///   their direction (the main road, whose ends are far away).
/// - Routes: cars follow fixed paths (local-space polylines along the lanes, corners rounded) that start and end at
///   a far end of the main road, so no car appears or vanishes in the middle of a street or out of a building
///   (user feedback 2026-12-07).
/// Every car keeps its distance to any car ahead of it in its lane, whichever road or route that car belongs to:
/// routes share streets (the plank street, the loops through the same side streets, the main road's near lane), and
/// cars on different routes drove through each other (package 7 check). Since 2026-12-10: real vehicle sizes, a car
/// about to turn also checks from the poses it will have, the cars coming up in the lane it turns into go first, and
/// the old give-up timer (which drove waiting cars into each other) is replaced by a first-come rule for two cars
/// that wait for each other.
/// Cars are pooled; nothing is allocated after start.
/// </summary>
public class StreetTraffic : MonoBehaviour
{
    [System.Serializable]
    public class Route
    {
        public Vector3[] points;
    }

    [SerializeField] PrototypeSettings settings;
    [Tooltip("Cars to pool; they are disabled until used.")]
    [SerializeField] List<Transform> cars = new List<Transform>();
    [Tooltip("Straight mode: half length of the road along its axis, metres.")]
    [SerializeField] float halfLength = 60f;
    [Tooltip("Straight mode: lane centres across the road, metres from its centre line.")]
    [SerializeField] float laneOffset = 1.75f;
    [Tooltip("Straight mode: 1 or -1 drives only that way along x; 0 both ways.")]
    [SerializeField] int oneWay = 0;
    [Tooltip("Route mode: fixed paths in local space. Empty: straight mode.")]
    [SerializeField] List<Route> routes = new List<Route>();
    [Tooltip("Seconds between cars. Negative: use the street values in PrototypeSettings.")]
    [SerializeField] float intervalMin = -1f;
    [SerializeField] float intervalMax = -1f;
    [Tooltip("Cars already on the road at start, so the road does not start empty.")]
    [SerializeField] int prewarm = 0;

    const float FollowGap = 9f;   // metres kept to the car ahead on the same route

    static readonly List<StreetTraffic> registry = new List<StreetTraffic>();
    /// <summary>All traffic: the enabled ones in play, every one in the scene in the editor (snapshots prewarm).</summary>
    static IEnumerable<StreetTraffic> All => Application.isPlaying ? registry : (IEnumerable<StreetTraffic>)FindObjectsByType<StreetTraffic>(FindObjectsSortMode.None);

    void OnEnable() => registry.Add(this);
    void OnDisable() => registry.Remove(this);

    // Vehicles that drive their own path (the film's scripted truck) and take part in the rules below: the traffic
    // keeps its distance to them and they to the traffic. Outside these rules the truck drove through about one
    // vehicle per pass (headset-free review 2026-12-13; the likely cause of "cars on top of each other").
    static readonly List<Transform> others = new List<Transform>();
    public static void Join(Transform vehicle) { if (!others.Contains(vehicle)) others.Add(vehicle); }
    public static void Leave(Transform vehicle) => others.Remove(vehicle);

    const float CarHalfWidth = 0.9f, CarHalfLength = 2.2f;   // fallback when a car has no mesh

    static readonly Dictionary<Transform, Vector2> halfSizes = new Dictionary<Transform, Vector2>();

    /// <summary>
    /// Half width and half length of a vehicle from its meshes, in its own frame (the trucks are twice a car's
    /// length: with one car size for all, a car crossing behind a truck's centre drove into its trailer).
    /// </summary>
    static Vector2 HalfSize(Transform car)
    {
        if (halfSizes.TryGetValue(car, out var h)) return h;
        bool any = false;
        var b = new Bounds();
        foreach (var f in car.GetComponentsInChildren<MeshFilter>(true))
        {
            if (f.sharedMesh == null) continue;
            var m = car.worldToLocalMatrix * f.transform.localToWorldMatrix;
            var mb = f.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                var p = m.MultiplyPoint3x4(corner);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        h = any ? new Vector2(Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)))
                : new Vector2(CarHalfWidth, CarHalfLength);
        halfSizes[car] = h;
        return h;
    }

    const float LaneHalfWidth = 1.8f;   // another car this far to the side of the path ahead is in the way
    const float MaxLaneReach = 3f;      // ...and at most this far, ahead of a corner
    const float CrossingReach = 12f;    // a crossing car is minded from this far

    /// <summary>
    /// True when the other car is in the way of a car standing at <paramref name="position"/> facing
    /// <paramref name="forward"/> with half size <paramref name="own"/>: in its lane going the same way (the lane
    /// widening a little ahead, so a car that has just turned a corner still counts), or across its path with a part
    /// of its body out in front of the bonnet. Oncoming traffic in the other lane never is. Distance: the bumper gap,
    /// given as the centre distance two cars with that gap would have, so FollowGap holds for trucks too.
    /// </summary>
    static bool InPath(Vector3 position, Vector3 forward, Vector2 own, Transform other, out float distance, out float centreAhead)
    {
        distance = float.MaxValue;
        centreAhead = 0f;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) return false;
        forward.Normalize();
        var right = new Vector3(forward.z, 0f, -forward.x);
        Vector3 d = other.position - position;
        d.y = 0f;
        float along = Vector3.Dot(d, forward);
        centreAhead = along;
        Vector3 otherForward = other.forward;
        otherForward.y = 0f;
        otherForward.Normalize();
        var otherRight = new Vector3(otherForward.z, 0f, -otherForward.x);
        Vector2 size = HalfSize(other);
        float reachAlong = size.x * Mathf.Abs(Vector3.Dot(otherRight, forward)) + size.y * Mathf.Abs(Vector3.Dot(otherForward, forward));
        // Only a body that reaches out in front of the bonnet: a truck beside or behind a turning car is not in its way
        // (that made the two wait for each other for good).
        if (along + reachAlong <= own.y || along - reachAlong > FollowGap * 2f) return false;
        float side = Mathf.Abs(Vector3.Dot(d, right));
        float heading = Vector3.Dot(otherForward, forward);
        if (heading < -0.5f) return false;
        distance = Mathf.Max(0.1f, along - reachAlong - own.y + 2f * CarHalfLength);
        if (heading > 0.7f) return along > 0f && side <= Mathf.Min(LaneHalfWidth + 0.6f * along, MaxLaneReach);
        if (along - reachAlong > CrossingReach) return false;
        float reach = own.x + size.x * Mathf.Abs(Vector3.Dot(otherRight, right))
                      + size.y * Mathf.Abs(Vector3.Dot(otherForward, right)) + 0.3f;
        return side <= reach;
    }

    static bool InPath(Transform car, Transform other, out float distance, out float centreAhead) =>
        InPath(car.position, car.forward, HalfSize(car), other, out distance, out centreAhead);

    /// <summary>
    /// Distance to the nearest car of any traffic in this one's way; MaxValue if none. Two cars each in the other's
    /// way (meeting at a junction) would both wait for ever: the one further on goes first (the other's centre lies
    /// less far ahead of it than its own lies ahead of the other), then the lower instance id.
    /// </summary>
    float AheadInLane(Active a) => Mathf.Min(GapAhead(a.car), TurnAhead(a));

    /// <summary>The gap to the nearest vehicle in this one's way, of any traffic or driving its own path; MaxValue if none.</summary>
    public static float GapAhead(Transform car)
    {
        float ahead = float.MaxValue;
        foreach (var traffic in All)
            foreach (var b in traffic.active)
                ahead = Mathf.Min(ahead, GapTo(car, b.car));
        for (int i = 0; i < others.Count; i++) ahead = Mathf.Min(ahead, GapTo(car, others[i]));
        return ahead;
    }

    static float GapTo(Transform car, Transform other)
    {
        if (other == car || !InPath(car, other, out float distance, out float otherAhead)) return float.MaxValue;
        if (InPath(other, car, out _, out float ownAhead)
            && (otherAhead < ownAhead - 0.01f || (Mathf.Abs(otherAhead - ownAhead) <= 0.01f && car.GetInstanceID() < other.GetInstanceID())))
            return float.MaxValue;
        return distance;
    }

    /// <summary>
    /// The vehicle a person stepping from `from` to `to` would walk into from the side or from behind: the step ends
    /// within `margin` of its footprint, not in front of its bumper (there the vehicle stops for the person,
    /// YieldFactor), and does not lead away from its side. Null if none.
    /// </summary>
    public static Transform BesideVehicle(Vector3 from, Vector3 to, float margin)
    {
        foreach (var traffic in All)
            foreach (var b in traffic.active)
                if (Beside(b.car, from, to, margin)) return b.car;
        for (int i = 0; i < others.Count; i++)
            if (Beside(others[i], from, to, margin)) return others[i];
        return null;
    }

    static bool Beside(Transform car, Vector3 from, Vector3 to, float margin)
    {
        Quaternion toLocal = Quaternion.Inverse(car.rotation);
        Vector3 local = toLocal * (to - car.position);
        Vector2 half = HalfSize(car);
        if (local.z > half.y || local.z <= -half.y - margin || Mathf.Abs(local.x) >= half.x + margin) return false;
        // Stepping away from the vehicle's side is always allowed: a truck that pulls up beside must not pin them there.
        return Mathf.Abs(local.x) <= Mathf.Abs((toLocal * (from - car.position)).x) + 1e-4f;
    }

    /// <summary>True when a vehicle placed at this pose has room: nothing within `margin` metres before or behind it.</summary>
    public static bool HasRoom(Transform vehicle, Vector3 position, Quaternion rotation, float margin)
    {
        Vector2 own = HalfSize(vehicle);
        own.y += margin;
        foreach (var traffic in All)
            foreach (var b in traffic.active)
                if (Footprints(position, rotation, own, b.car.position, b.car.rotation, HalfSize(b.car))) return false;
        for (int i = 0; i < others.Count; i++)
            if (others[i] != vehicle
                && Footprints(position, rotation, own, others[i].position, others[i].rotation, HalfSize(others[i]))) return false;
        return true;
    }

    /// <summary>The speed a vehicle on its own path may drive now: the gap rules and the people in its way applied.</summary>
    public static float SpeedAmongTraffic(Transform vehicle, float speed) =>
        FollowSpeed(speed, GapAhead(vehicle)) * YieldFactor(vehicle);

    static readonly float[] TurnLook = { 3f, 6f, 9f };

    /// <summary>
    /// A route car about to turn (user feedback 2026-12-10: a car turned into a truck driving beside it, a car from
    /// a side street pulled in beside one already in the lane): from the poses it will have a few metres on, the cars
    /// it will meet across its path, and the cars coming up behind in the lane it turns into, which go first. Gap as
    /// in <see cref="InPath(Vector3, Vector3, Vector2, Transform, out float, out float)"/>; MaxValue if clear.
    /// </summary>
    float TurnAhead(Active a)
    {
        if (!RouteMode) return float.MaxValue;
        Vector3 forward = a.car.forward;
        forward.y = 0f;
        forward.Normalize();
        var own = HalfSize(a.car);
        var c = cumulative[a.route];
        float end = c[c.Length - 1];
        float ahead = float.MaxValue;
        foreach (float s in TurnLook)
        {
            if (a.distance + s + 0.5f >= end) break;
            Vector3 at = transform.TransformPoint(PointAt(a.route, a.distance + s));
            Vector3 tangent = transform.TransformPoint(PointAt(a.route, a.distance + s + 0.5f)) - at;
            tangent.y = 0f;
            if (tangent.sqrMagnitude < 1e-6f) continue;
            tangent.Normalize();
            if (Vector3.Dot(tangent, forward) > 0.9f) continue;   // no turn within s: the lane check covers it
            var right = new Vector3(tangent.z, 0f, -tangent.x);
            foreach (var traffic in All)
                foreach (var b in traffic.active)
                    if (TurnBlocked(a.car, b.car, at, tangent, right, own)) ahead = Mathf.Min(ahead, s);
            for (int i = 0; i < others.Count; i++)
                if (TurnBlocked(a.car, others[i], at, tangent, right, own)) ahead = Mathf.Min(ahead, s);
        }
        // Wait short of the turn: a gap under FollowGap stops the car.
        return ahead == float.MaxValue ? ahead : Mathf.Min(ahead, FollowGap - 0.1f);
    }

    /// <summary>True when another vehicle is in the way of the pose (at, tangent) the car will have a few metres on.</summary>
    static bool TurnBlocked(Transform car, Transform other, Vector3 at, Vector3 tangent, Vector3 right, Vector2 own)
    {
        // A car that already waits for this one (it is in that car's way) lets it go first.
        if (other == car || InPath(other, car, out _, out _)) return false;
        Vector3 d = other.position - at;
        d.y = 0f;
        float along = Vector3.Dot(d, tangent), side = Mathf.Abs(Vector3.Dot(d, right));
        Vector3 bf = other.forward;
        bf.y = 0f;
        bf.Normalize();
        bool sameWay = Vector3.Dot(bf, tangent) > 0.85f;
        // Coming up behind in that lane, or beside the pose: it has the right of way.
        bool behind = sameWay && side < LaneHalfWidth && along < own.y + HalfSize(other).y + 2f && along > -12f;
        return behind || InPath(at, tangent, own, other, out _, out _);
    }

    const float PersonStop = 4f;        // a car stands this far short of a person in its path
    const float PersonSlow = 12f;       // and starts slowing from this far
    const float PersonHalfWidth = 1.4f; // half the car plus a margin: a person this far to the side is in the way

    /// <summary>
    /// Speed factor 0..1 for the people in this car's path (TrafficYield): 0 within PersonStop, easing up to 1 at
    /// PersonSlow. Public for tests.
    /// </summary>
    public static float YieldFactor(Transform car)
    {
        Vector3 forward = car.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) return 1f;
        forward.Normalize();
        var right = new Vector3(forward.z, 0f, -forward.x);
        float factor = 1f;
        foreach (var person in TrafficYield.All)
        {
            if (person == null || !person.isActiveAndEnabled || person.WaitingFor == car) continue;
            Vector3 d = person.transform.position - car.position;
            d.y = 0f;
            float along = Vector3.Dot(d, forward);
            // A person beside the bonnet still counts (-1 m): the car must not roll on through them.
            if (along < -1f || along > PersonSlow) continue;
            if (Mathf.Abs(Vector3.Dot(d, right)) > PersonHalfWidth) continue;
            factor = Mathf.Min(factor, Mathf.Clamp01((along - PersonStop) / (PersonSlow - PersonStop)));
        }
        return factor;
    }

    /// <summary>True when no car of any traffic is within the follow gap of a world position.</summary>
    static bool Clear(Vector3 position, Transform except = null)
    {
        foreach (var traffic in All)
            foreach (var b in traffic.active)
                if (b.car != except && Vector3.Distance(b.car.position, position) < FollowGap) return false;
        return true;
    }

    /// <summary>Number of cars on the road now; for checks.</summary>
    public int ActiveCount => active.Count;

    class Active { public Transform car; public float speed; public float direction; public int route; public float distance; }

    /// <summary>The gap to other traffic in this car's way (any road or route). No give-up timer: driving on after a
    /// wait is what put cars inside each other (2026-12-10).</summary>
    float CrossTrafficAhead(Active a) => AheadInLane(a);
    readonly List<Active> active = new List<Active>();
    readonly Queue<Transform> idle = new Queue<Transform>();
    float[][] cumulative;
    float nextSpawn;
    bool initialized;

    float IntervalMin => intervalMin >= 0f ? intervalMin : settings.carIntervalMin;
    float IntervalMax => intervalMax >= 0f ? intervalMax : settings.carIntervalMax;
    bool RouteMode => routes != null && routes.Count > 0;

    public IReadOnlyList<Route> Routes => routes;

    /// <summary>
    /// The neighbourhood's side streets are one way and alternate from west to east: the westmost is southbound
    /// (traffic in from the main road, driving towards -z), the next northbound, and so on. One exception: the street
    /// right of the trainee (the first east of x = 0) is southbound too, so the cars that cross under the plank drive on
    /// into the neighbourhood instead of straight back out to the main road (user feedback 2026-12-10). Used by the
    /// route builder and by the parked cars, which face the way the traffic drives.
    /// </summary>
    public static bool SideStreetIsSouthbound(float x, IList<float> sideStreets)
    {
        if (x > 0f)
        {
            bool firstEast = true;
            foreach (float other in sideStreets) if (other > 0f && other < x - 0.01f) firstEast = false;
            if (firstEast) return true;
        }
        int index = 0;
        foreach (float other in sideStreets) if (other < x - 0.01f) index++;
        return index % 2 == 0;
    }

    /// <summary>The first northbound side street east of x (the way out to the main road), or NaN.</summary>
    public static float NextNorthboundStreet(float x, IList<float> sideStreets)
    {
        float best = float.NaN;
        foreach (float other in sideStreets)
            if (other > x + 0.01f && !SideStreetIsSouthbound(other, sideStreets) && (float.IsNaN(best) || other < best)) best = other;
        return best;
    }

    void Start()
    {
        Prewarm();
        nextSpawn = Time.time + Random.Range(0.5f, IntervalMax);
    }

    /// <summary>Pools the cars and places the prewarm cars along the road. Also used by editor snapshots.</summary>
    public void Prewarm()
    {
        if (initialized) return;
        initialized = true;
        foreach (var car in cars)
        {
            car.gameObject.SetActive(false);
            idle.Enqueue(car);
        }
        if (RouteMode)
        {
            cumulative = new float[routes.Count][];
            for (int r = 0; r < routes.Count; r++)
            {
                var p = routes[r].points;
                cumulative[r] = new float[p.Length];
                for (int i = 1; i < p.Length; i++) cumulative[r][i] = cumulative[r][i - 1] + Vector3.Distance(p[i - 1], p[i]);
            }
        }
        for (int i = 0; i < prewarm && idle.Count > 0; i++)
        {
            if (RouteMode)
            {
                // Somewhere along the middle of the routes, one route after the other (skipped if too close to another).
                int r = i % routes.Count;
                float length = cumulative[r][cumulative[r].Length - 1];
                SpawnOnRoute(r, Random.Range(0.2f, 0.8f) * length);
            }
            else
            {
                var a = Spawn();
                if (a == null) continue;
                var p = a.car.localPosition;
                a.car.localPosition = new Vector3(Random.Range(-halfLength, halfLength) * 0.9f, p.y, p.z);
                if (!Clear(a.car.position, a.car)) Retire(active.Count - 1);
            }
        }
    }

    void Update()
    {
        if (Time.time >= nextSpawn && idle.Count > 0)
        {
            if (RouteMode) SpawnOnRoute(Random.Range(0, routes.Count), 0f);
            else Spawn();
            nextSpawn = Time.time + Random.Range(IntervalMin, IntervalMax);
        }

        if (RouteMode) UpdateRoutes();
        else UpdateStraight();
    }

    void UpdateStraight()
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var a = active[i];
            // Same lane: the cars going the same way. Keep the gap to the one ahead instead of driving through it.
            float x = a.car.localPosition.x * a.direction;
            float ahead = float.MaxValue;
            foreach (var b in active)
            {
                if (b == a || b.direction != a.direction) continue;
                float bx = b.car.localPosition.x * a.direction;
                if (bx > x) ahead = Mathf.Min(ahead, bx - x);
            }
            ahead = Mathf.Min(ahead, CrossTrafficAhead(a));
            Vector3 was = a.car.localPosition;
            a.car.localPosition += Vector3.right * (a.direction * FollowSpeed(a.speed, ahead) * YieldFactor(a.car) * Time.deltaTime);
            if (SteppedInto(a.car, transform.TransformPoint(was), a.car.rotation)) a.car.localPosition = was;
            if (Mathf.Abs(a.car.localPosition.x) > halfLength) Retire(i);
        }
    }

    void UpdateRoutes()
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var a = active[i];
            float speed = a.speed;
            // Keep the gap to the nearest car ahead on the same route: no overtaking through each other.
            float ahead = float.MaxValue;
            foreach (var b in active)
            {
                if (b == a || b.route != a.route || b.distance <= a.distance) continue;
                ahead = Mathf.Min(ahead, b.distance - a.distance);
            }
            ahead = Mathf.Min(ahead, CrossTrafficAhead(a));
            float wasDistance = a.distance;
            Vector3 wasPosition = a.car.position;
            Quaternion wasRotation = a.car.rotation;
            a.distance += FollowSpeed(speed, ahead) * YieldFactor(a.car) * Time.deltaTime;
            var c = cumulative[a.route];
            if (a.distance >= c[c.Length - 1]) { Retire(i); continue; }
            Place(a);
            if (SteppedInto(a.car, wasPosition, wasRotation)) { a.distance = wasDistance; Place(a); }
        }
    }

    /// <summary>
    /// Last guard against driving into another vehicle: true when the car's new footprint overlaps a vehicle of any
    /// traffic that its footprint before the step did not. The gap rules above decide who waits; with long frames
    /// (the editor streaming to a headset, 20 fps) a car could still step into a crossing truck (user, 2026-12-11).
    /// </summary>
    public static bool SteppedInto(Transform car, Vector3 wasPosition, Quaternion wasRotation)
    {
        Vector2 own = HalfSize(car);
        foreach (var t in registry)
            foreach (var b in t.active)
                if (NewlyOverlaps(car, own, wasPosition, wasRotation, b.car)) return true;
        for (int i = 0; i < others.Count; i++)
            if (NewlyOverlaps(car, own, wasPosition, wasRotation, others[i])) return true;
        return false;
    }

    static bool NewlyOverlaps(Transform car, Vector2 own, Vector3 wasPosition, Quaternion wasRotation, Transform b)
    {
        if (b == car || (b.position - car.position).sqrMagnitude > 400f) return false;
        Vector2 other = HalfSize(b);
        return Footprints(car.position, car.rotation, own, b.position, b.rotation, other)
               && !Footprints(wasPosition, wasRotation, own, b.position, b.rotation, other);
    }

    /// <summary>True when two vehicle footprints (rectangles on the ground, half sizes x across, y along) overlap.</summary>
    public static bool Footprints(Vector3 pa, Quaternion ra, Vector2 ha, Vector3 pb, Quaternion rb, Vector2 hb)
    {
        Vector3 ax = ra * Vector3.right, az = ra * Vector3.forward, bx = rb * Vector3.right, bz = rb * Vector3.forward;
        Vector3 d = pb - pa;
        // Separating axes: the four edge directions (no array: this runs per vehicle pair per frame).
        return !(Apart(ax, d, ax, az, ha, bx, bz, hb) || Apart(az, d, ax, az, ha, bx, bz, hb)
                 || Apart(bx, d, ax, az, ha, bx, bz, hb) || Apart(bz, d, ax, az, ha, bx, bz, hb));
    }

    static bool Apart(Vector3 axis, Vector3 d, Vector3 ax, Vector3 az, Vector2 ha, Vector3 bx, Vector3 bz, Vector2 hb)
    {
        float a = ha.x * Mathf.Abs(Vector3.Dot(ax, axis)) + ha.y * Mathf.Abs(Vector3.Dot(az, axis));
        float b = hb.x * Mathf.Abs(Vector3.Dot(bx, axis)) + hb.y * Mathf.Abs(Vector3.Dot(bz, axis));
        return Mathf.Abs(Vector3.Dot(d, axis)) > a + b;
    }

    static float FollowSpeed(float speed, float ahead)
    {
        if (ahead < FollowGap) return 0f;
        if (ahead < FollowGap * 2f) return speed * (ahead - FollowGap) / FollowGap;
        return speed;
    }

    void Retire(int index)
    {
        var a = active[index];
        a.car.gameObject.SetActive(false);
        idle.Enqueue(a.car);
        active.RemoveAt(index);
    }

    Active Spawn()
    {
        float direction = oneWay != 0 ? Mathf.Sign(oneWay) : (Random.value < 0.5f ? 1f : -1f);
        // The entry must be clear of the last car in on that lane.
        foreach (var b in active)
            if (b.direction == direction && Mathf.Abs(b.car.localPosition.x + direction * halfLength) < FollowGap * 1.5f) return null;
        if (!Clear(transform.TransformPoint(new Vector3(-direction * halfLength, 0f, direction * -laneOffset)))) return null;
        var car = idle.Dequeue();
        // Traffic drives on the right: the lane depends on the direction.
        car.localPosition = new Vector3(-direction * halfLength, car.localPosition.y, direction * -laneOffset);
        car.localRotation = Quaternion.LookRotation(Vector3.right * direction, Vector3.up);
        car.gameObject.SetActive(true);
        var a = new Active { car = car, speed = Random.Range(settings.carSpeedMin, settings.carSpeedMax), direction = direction };
        active.Add(a);
        return a;
    }

    /// <summary>A car on a route at a distance from its start; null when the start is still occupied.</summary>
    Active SpawnOnRoute(int route, float distance)
    {
        foreach (var b in active)
            if (b.route == route && Mathf.Abs(b.distance - distance) < FollowGap * 1.5f) return null;
        if (!Clear(transform.TransformPoint(PointAt(route, distance)))) return null;
        var car = idle.Dequeue();
        var a = new Active { car = car, route = route, distance = distance, speed = Random.Range(settings.carSpeedMin, settings.carSpeedMax) };
        car.gameObject.SetActive(true);
        active.Add(a);
        Place(a);
        return a;
    }

    Vector3 PointAt(int route, float distance)
    {
        var p = routes[route].points;
        var c = cumulative[route];
        int i = 1;
        while (i < p.Length - 1 && c[i] < distance) i++;
        float segment = c[i] - c[i - 1];
        return Vector3.Lerp(p[i - 1], p[i], Mathf.Clamp01(segment > 1e-4f ? (distance - c[i - 1]) / segment : 0f));
    }

    void Place(Active a)
    {
        // Both axles on the route, the body between them. Posed at its centre along the route's tangent, a vehicle's
        // tail swung out in every turn: a truck's by over 2 m, across the far kerb and the pedestrian (review 2026-12-13).
        float axle = AxleFromCentre(a.car);
        Vector3 front = PointAt(a.route, a.distance + axle), rear = PointAt(a.route, a.distance - axle);
        a.car.localPosition = (front + rear) * 0.5f;
        var forward = front - rear;
        forward.y = 0f;
        if (forward.sqrMagnitude > 1e-6f) a.car.localRotation = Quaternion.LookRotation(forward, Vector3.up);
    }

    /// <summary>Distance from a vehicle's centre to each axle, metres: both are kept on its path in a turn.</summary>
    public static float AxleFromCentre(Transform vehicle) => HalfSize(vehicle).y * 0.6f;
}
