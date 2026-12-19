using System;
using System.Collections.Generic;
using Cameras;
using Character;
using DynamicTrackAcoustics.Core;
using HarmonyLib;
using Helpers;
using Model;
using Model.Definition.Data;
using Track;
using UnityEngine;

namespace DynamicTrackAcoustics.Adapters
{
    // Game adapters: the only code that reads Railroader.dll. The game API is documented in info.md, section 9.
    // Track positions in the game graph are in game coordinates; Unity world = WorldTransformer.GameToWorld(game).

    /// <summary>
    /// Cars on the railroad near the camera, with their consist, speed, load, brake pressure and every axle's track
    /// position. The game only stores the wheel bounds and truck centres, so axle positions are derived from the car
    /// definition (trucks, or the wheelsets of a steam locomotive) relative to <c>Car.WheelBoundsF</c>.
    /// </summary>
    internal sealed class GameTrainSource : ITrainSource
    {
        /// <summary>Cars farther than this from the camera are not tracked (the engine hears nothing past 100 m).</summary>
        private const float TrackRadiusM = 300f;
        private const float LbToKg = 0.45359237f;
        private const float LoadedFraction = 0.25f;
        /// <summary>Axle spacing within a truck (5 ft 8 in freight truck). The game measures it from the 3D model.</summary>
        private const float TruckAxleSpacingM = 1.73f;
        private const float DefaultWheelDiameterM = 0.84f;

        private static readonly AccessTools.FieldRef<Car, TruckDefinition> TruckDefinitionRef =
            TryFieldRef<TruckDefinition>("_truckDefinition");

        /// <summary>Axle positions behind WheelBoundsF (metres, front to rear) and per-axle data of one car.</summary>
        private sealed class AxleLayout
        {
            public float[] BackM;
            public bool[] Driven;
            /// <summary>Truck of each axle (-1 = none), see AxleSnapshot.Truck.</summary>
            public int[] Truck;
            public bool RigidDrivers;
            public float WheelDiameterM;
        }

        private readonly List<CarSnapshot> _cars = new List<CarSnapshot>();
        private readonly Dictionary<string, CarSnapshot> _snapshots = new Dictionary<string, CarSnapshot>();
        private readonly Dictionary<string, AxleLayout> _layouts = new Dictionary<string, AxleLayout>();
        private readonly Dictionary<string, KeyValuePair<string, int>> _consist = new Dictionary<string, KeyValuePair<string, int>>();
        private readonly Action<string> _warn;
        private readonly HashSet<string> _warned = new HashSet<string>();

        public GameTrainSource(Action<string> warn)
        {
            _warn = warn;
        }

        public IReadOnlyList<CarSnapshot> GetCars()
        {
            _cars.Clear();
            _consist.Clear();
            var tc = TrainController.Shared;
            var graph = Graph.Shared;
            var cam = Camera.main;
            if (tc == null || graph == null || cam == null) return _cars;

            Vector3 camGame = WorldTransformer.WorldToGame(cam.transform.position);
            float r2 = TrackRadiusM * TrackRadiusM;

            foreach (var car in tc.CarsOnRailroad)
            {
                if (car == null || car.id == null) continue;
                try
                {
                    var front = car.WheelBoundsF;
                    if (!front.IsValid) continue;
                    if ((graph.GetPosition(front) - camGame).sqrMagnitude > r2) continue;

                    var snap = Snapshot(car);
                    if (Fill(car, snap, graph)) _cars.Add(snap);
                }
                catch (Exception e)
                {
                    if (_warned.Add(car.id)) _warn?.Invoke("car " + car.id + " skipped: " + e.Message);
                }
            }
            return _cars;
        }

        private CarSnapshot Snapshot(Car car)
        {
            CarSnapshot snap;
            if (!_snapshots.TryGetValue(car.id, out snap))
            {
                snap = new CarSnapshot { Id = car.id };
                _snapshots[car.id] = snap;
            }
            snap.Name = car.DisplayName;
            return snap;
        }

        private bool Fill(Car car, CarSnapshot snap, Graph graph)
        {
            var layout = Layout(car);
            if (layout == null || layout.BackM.Length == 0) return false;

            ResolveConsist(car);
            var c = _consist[car.id];
            snap.TrainId = c.Key;
            snap.IndexInTrain = c.Value;
            snap.SpeedMps = car.velocity; // m/s, positive towards the car's F end = axle 0
            snap.MassKg = car.Weight * LbToKg;
            snap.IsLoaded = car.IsLocomotive || car.LoadFraction >= LoadedFraction;
            snap.BrakeCylinderPsi = car.air != null ? car.air.BrakeCylinder.Pressure : 0f;
            // The game's brake force: max(hand brake % x BrakeForceMultiplierHandbrake, cylinder / 64 psi).
            snap.HandbrakeForce = car.air != null ? car.air.handbrakePercent * Car.BrakeForceMultiplierHandbrake : 0f;
            snap.RigidDrivers = layout.RigidDrivers;
            snap.WheelDiameterM = layout.WheelDiameterM;

            snap.Axles.Clear();
            var front = car.WheelBoundsF;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < layout.BackM.Length; i++)
            {
                var loc = graph.LocationByMoving(front, -layout.BackM[i]);
                if (loc.segment == null) continue;
                Vector3 world = WorldTransformer.GameToWorld(graph.GetPosition(loc));
                sum += world;
                snap.Axles.Add(new AxleSnapshot
                {
                    SegmentId = loc.segment.id,
                    DistanceAlongSegmentM = loc.DistanceTo(TrackSegment.End.A),
                    WorldPosition = new Vec3(world.x, world.y, world.z),
                    Driven = layout.Driven[i],
                    Truck = layout.Truck[i]
                });
            }
            if (snap.Axles.Count == 0) return false;
            sum /= snap.Axles.Count;
            snap.Position = new Vec3(sum.x, sum.y, sum.z);
            return true;
        }

        /// <summary>Consist id = id of the first car of the coupled chain; the game has no consist class.</summary>
        private void ResolveConsist(Car car)
        {
            if (_consist.ContainsKey(car.id)) return;
            string trainId = null;
            int index = 0;
            foreach (var c in car.EnumerateCoupled(Car.LogicalEnd.A))
            {
                if (c == null || c.id == null) continue;
                if (trainId == null) trainId = c.id;
                _consist[c.id] = new KeyValuePair<string, int>(trainId, index++);
            }
            if (!_consist.ContainsKey(car.id)) _consist[car.id] = new KeyValuePair<string, int>(car.id, 0);
        }

        private AxleLayout Layout(Car car)
        {
            AxleLayout layout;
            if (_layouts.TryGetValue(car.id, out layout)) return layout;
            layout = car is SteamLocomotive steam ? SteamLayout(steam) : TruckLayout(car);
            _layouts[car.id] = layout;
            return layout;
        }

        /// <summary>
        /// Steam locomotive: every wheelset of the definition (leading, drivers, trailing), positioned the way
        /// SteamLocomotiveWheelAnimator does. Only the main driver group is driven.
        /// </summary>
        private static AxleLayout SteamLayout(SteamLocomotive loco)
        {
            var def = loco.LocoDefinition;
            var back = new List<float>();
            var driven = new List<bool>();
            var trucks = new List<int>();
            if (def?.Wheelsets != null)
            {
                float head = def.PositionHead - loco.wheelInsetF;
                for (int w = 0; w < def.Wheelsets.Count; w++)
                {
                    var ws = def.Wheelsets[w];
                    if (ws == null) continue;
                    int n = Math.Max(1, ws.NumberOfAxles);
                    float start = n > 1 ? -ws.Offset - ws.Length / 2f : -ws.Offset;
                    float step = n > 1 ? ws.Length / (n - 1) : 0f;
                    for (int k = 0; k < n; k++)
                    {
                        back.Add(head + start + k * step);
                        driven.Add(w == def.MainDriverIndex);
                        // The rigid driver group squeals as one "truck"; pony and trailing trucks steer and do not.
                        trucks.Add(w == def.MainDriverIndex ? 0 : -1);
                    }
                }
            }
            float d = def != null && def.MainDriverIndex >= 0 && def.MainDriverIndex < (def.Wheelsets?.Count ?? 0)
                ? def.Wheelsets[def.MainDriverIndex].Diameter
                : 0f;
            var layout = Sorted(back, driven, trucks, d > 0.3f ? d : 1.4f);
            layout.RigidDrivers = true;
            return layout;
        }

        /// <summary>Cars, tenders and diesels: two trucks from the definition's truck geometry.</summary>
        private static AxleLayout TruckLayout(Car car)
        {
            var geom = car.Definition.CalculateTruckGeometry();
            var truck = TruckDefinitionRef != null ? TruckDefinitionRef(car) : null;
            var diesel = car.Definition as DieselLocomotiveDefinition;

            int perTruck = truck != null && truck.NumberOfAxles > 0 ? truck.NumberOfAxles : 2;
            if (diesel != null && truck == null) perTruck = diesel.NumMotors >= 6 ? 3 : 2;

            float frontTruck = geom.InsetFront - car.wheelInsetF;
            var back = new List<float>();
            var driven = new List<bool>();
            var trucks = new List<int>();
            int t = 0;
            foreach (float centre in new[] { frontTruck, frontTruck + geom.Separation })
            {
                float start = centre - TruckAxleSpacingM * (perTruck - 1) / 2f;
                for (int k = 0; k < perTruck; k++)
                {
                    back.Add(start + k * TruckAxleSpacingM);
                    driven.Add(car is DieselLocomotive);
                    trucks.Add(t);
                }
                t++;
            }

            float d = truck != null ? truck.Diameter : 0f;
            if (d < 0.3f && diesel != null) d = diesel.WheelDiameterIn * 0.0254f;
            return Sorted(back, driven, trucks, d > 0.3f ? d : DefaultWheelDiameterM);
        }

        private static AxleLayout Sorted(List<float> back, List<bool> driven, List<int> trucks, float diameter)
        {
            var idx = new int[back.Count];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            Array.Sort(idx, (x, y) => back[x].CompareTo(back[y]));
            var layout = new AxleLayout
            {
                BackM = new float[idx.Length], Driven = new bool[idx.Length], Truck = new int[idx.Length], WheelDiameterM = diameter
            };
            for (int i = 0; i < idx.Length; i++)
            {
                layout.BackM[i] = back[idx[i]];
                layout.Driven[i] = driven[idx[i]];
                layout.Truck[i] = trucks[idx[i]];
            }
            return layout;
        }

        private static AccessTools.FieldRef<Car, T> TryFieldRef<T>(string field)
        {
            try { return AccessTools.FieldRefAccess<Car, T>(field); }
            catch { return null; }
        }
    }

    /// <summary>
    /// Track segments from the game graph: MOW posted class, length, switch frogs/heels and tunnel/steel bridge flags.
    /// The game stores no frog positions; the frog is measured once per switch with SwitchGeometry.MeasureRailApproach
    /// (where the inner rails cross) and the heel is 1.5 m past it, as in the game's own switch geometry.
    /// </summary>
    internal sealed class GameTrackInfo : ITrackInfo
    {
        private const float HeelPastFrogM = 1.5f;
        private const float FallbackFrogM = 20f;

        private sealed class SegmentInfo
        {
            public TrackSegment Segment;
            public List<TrackFeature> Features;
        }

        private readonly Dictionary<string, SegmentInfo> _segments = new Dictionary<string, SegmentInfo>();
        private readonly Dictionary<string, float> _frogByNode = new Dictionary<string, float>();
        private readonly Dictionary<string, JointGrid> _grids = new Dictionary<string, JointGrid>();
        private readonly Action<string> _info;
        private readonly Action<string> _warn;
        private bool _warnedFrog;
        private bool _gridsBuilt;
        private bool _classesLogged;
        private float _builtAt;

        public GameTrackInfo(Action<string> info, Action<string> warn)
        {
            _info = info;
            _warn = warn;
        }

        /// <summary>
        /// Continuous chainage over the whole track graph, so rails run on across segment boundaries: a breadth-first
        /// walk gives every segment the chainage of the node it was reached from, growing away from that node. Where
        /// the graph closes a loop, one node gets a mismatch (one short or long rail), as on a real railway.
        /// </summary>
        public JointGrid GetJointGrid(string segmentId)
        {
            if (segmentId == null) return JointGrid.Local;
            if (!_gridsBuilt) BuildGrids();
            if (!_classesLogged && Time.realtimeSinceStartup - _builtAt > 30f) LogClasses();
            JointGrid g;
            if (_grids.TryGetValue(segmentId, out g)) return g;
            var seg = Info(segmentId)?.Segment;
            if (seg == null) return JointGrid.Local;
            Walk(Graph.Shared, seg, JointGrid.Local); // added after the walk (map editor, new track)
            return _grids.TryGetValue(segmentId, out g) ? g : JointGrid.Local;
        }

        /// <summary>MOW mirrors the posted classes onto the segments after load; log them again once that has happened.</summary>
        private void LogClasses()
        {
            _classesLogged = true;
            var graph = Graph.Shared;
            if (graph == null) return;
            var classes = new int[6];
            foreach (var seg in graph.AllSegments)
            {
                if (seg == null || seg.Ephemeral) continue;
                int c = seg.PostedTrackClass;
                classes[c >= 1 && c <= 5 ? c : 0]++;
            }
            _info?.Invoke(string.Format("track: posted class 1-5 after 30 s = {0}/{1}/{2}/{3}/{4} (other {5})",
                classes[1], classes[2], classes[3], classes[4], classes[5], classes[0]));
        }

        private void BuildGrids()
        {
            _gridsBuilt = true;
            _builtAt = Time.realtimeSinceStartup;
            var graph = Graph.Shared;
            if (graph == null) return;
            var lengths = new List<float>();
            var classes = new int[6];
            try
            {
                foreach (var seg in graph.AllSegments)
                {
                    if (seg == null || seg.id == null || seg.Ephemeral) continue;
                    lengths.Add(seg.GetLength());
                    int c = seg.PostedTrackClass;
                    classes[c >= 1 && c <= 5 ? c : 0]++;
                    if (!_grids.ContainsKey(seg.id)) Walk(graph, seg, JointGrid.Local);
                }
            }
            catch (Exception e)
            {
                _warn?.Invoke("joint grid walk failed, joints restart per segment: " + e.Message);
                return;
            }
            if (lengths.Count == 0) return;
            lengths.Sort();
            float P(float q) => lengths[Math.Min(lengths.Count - 1, (int)(q * lengths.Count))];
            _info?.Invoke(string.Format("track: {0} segments, length p10/median/p90 = {1:F1}/{2:F1}/{3:F1} m; posted class 1-5 = {4}/{5}/{6}/{7}/{8} (other {9})",
                lengths.Count, P(0.1f), P(0.5f), P(0.9f), classes[1], classes[2], classes[3], classes[4], classes[5], classes[0]));
        }

        private void Walk(Graph graph, TrackSegment start, JointGrid startGrid)
        {
            var queue = new Queue<TrackSegment>();
            _grids[start.id] = startGrid;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var s = queue.Dequeue();
                var g = _grids[s.id];
                float len = s.GetLength();
                Visit(graph, s.a, g.ChainageAt(0f), queue);
                Visit(graph, s.b, g.ChainageAt(len), queue);
            }
        }

        private void Visit(Graph graph, TrackNode node, double chainageAtNode, Queue<TrackSegment> queue)
        {
            if (node == null) return;
            var connected = graph.SegmentsConnectedTo(node);
            if (connected == null) return;
            for (int i = 0; i < connected.Count; i++)
            {
                var n = connected[i];
                if (n == null || n.id == null || n.Ephemeral || _grids.ContainsKey(n.id)) continue;
                // Chainage grows away from the shared node.
                _grids[n.id] = n.a == node
                    ? new JointGrid(chainageAtNode, 1)
                    : new JointGrid(chainageAtNode + n.GetLength(), -1);
                queue.Enqueue(n);
            }
        }

        /// <summary>
        /// Editor class from the active map's Map.json ("startingClass" per segment, written by the map customizer
        /// mod, which the game does not read), else the game's MOW posted class.
        /// </summary>
        public int GetTrackClass(string segmentId)
        {
            if (segmentId == null) return 0;
            if (_mapClasses == null) _mapClasses = LoadMapClasses();
            int c;
            if (_mapClasses.TryGetValue(segmentId, out c)) return c;
            var seg = Info(segmentId)?.Segment;
            if (seg == null) return 0;
            c = seg.PostedTrackClass;
            return c >= 1 && c <= 5 ? c : 0;
        }

        private Dictionary<string, int> _mapClasses;

        /// <summary>
        /// Reads every "startingClass" keyed by segment id from Map.json: in graph.segments and in any top-level
        /// mod section with a "tracks" object (e.g. "traincody.pathTerrainMask").
        /// </summary>
        private Dictionary<string, int> LoadMapClasses()
        {
            var result = new Dictionary<string, int>();
            string path = null;
            try
            {
                path = Game.ActiveMapDefinition.MapDataAbsolutePath;
                if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
                {
                    _info?.Invoke("track: no map data file, using posted classes");
                    return result;
                }
                var root = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(path));
                ReadClasses(root.SelectToken("graph.segments") as Newtonsoft.Json.Linq.JObject, result);
                foreach (var prop in root.Properties())
                    ReadClasses((prop.Value as Newtonsoft.Json.Linq.JObject)?["tracks"] as Newtonsoft.Json.Linq.JObject, result);

                var counts = new int[6];
                foreach (var v in result.Values) counts[v]++;
                _info?.Invoke(string.Format("track: map editor classes for {0} segments from {1}; class 1-5 = {2}/{3}/{4}/{5}/{6}, other segments use the posted class",
                    result.Count, path, counts[1], counts[2], counts[3], counts[4], counts[5]));
            }
            catch (Exception e)
            {
                _warn?.Invoke("could not read track classes from " + (path ?? "map data") + ": " + e.Message);
            }
            return result;
        }

        private static void ReadClasses(Newtonsoft.Json.Linq.JObject segments, Dictionary<string, int> into)
        {
            if (segments == null) return;
            foreach (var p in segments.Properties())
            {
                var token = (p.Value as Newtonsoft.Json.Linq.JObject)?["startingClass"];
                if (token == null || token.Type != Newtonsoft.Json.Linq.JTokenType.Integer) continue;
                int c = (int)token;
                if (c >= 1 && c <= 5) into[p.Name] = c;
            }
        }

        public float GetSegmentLength(string segmentId)
        {
            var seg = Info(segmentId)?.Segment;
            return seg != null ? seg.GetLength() : 0f;
        }

        public IReadOnlyList<TrackFeature> GetFeatures(string segmentId)
        {
            var info = Info(segmentId);
            if (info == null) return null;
            if (info.Features == null) info.Features = BuildFeatures(info.Segment);
            return info.Features;
        }

        public StructureKind GetStructure(string segmentId, float distanceAlongSegmentM, Vec3 worldPosition)
        {
            var seg = Info(segmentId)?.Segment;
            if (seg == null) return StructureKind.None;
            var f = seg.flags;
            if ((f & TrackSegment.Flags.Tunnel) != 0) return StructureKind.Tunnel;
            if ((f & TrackSegment.Flags.Bridge) != 0)
                return (f & TrackSegment.Flags.BridgeSupportsSteel) != 0 ? StructureKind.SteelBridge : StructureKind.Bridge;
            return StructureKind.None;
        }

        public float GetCurvatureDegrees(string segmentId, float distanceAlongSegmentM)
        {
            var seg = Info(segmentId)?.Segment;
            var graph = Graph.Shared;
            if (seg == null || graph == null) return 0f;
            try
            {
                float len = seg.GetLength();
                float d = len > 0f ? Mathf.Clamp(distanceAlongSegmentM, 0f, len) : 0f;
                return graph.CurvatureAtLocation(new Location(seg, d, TrackSegment.End.A));
            }
            catch (Exception e)
            {
                if (!_warnedCurvature)
                {
                    _warnedCurvature = true;
                    _warn?.Invoke("curvature unavailable, flange squeal only on switches: " + e.Message);
                }
                return 0f;
            }
        }

        private bool _warnedCurvature;

        private SegmentInfo Info(string segmentId)
        {
            if (segmentId == null) return null;
            SegmentInfo info;
            if (_segments.TryGetValue(segmentId, out info) && info.Segment != null) return info;
            var graph = Graph.Shared;
            var seg = graph != null ? graph.GetSegment(segmentId) : null;
            if (seg == null) return null;
            info = new SegmentInfo { Segment = seg };
            _segments[segmentId] = info;
            return info;
        }

        private List<TrackFeature> BuildFeatures(TrackSegment seg)
        {
            var list = new List<TrackFeature>();
            var graph = Graph.Shared;
            if (graph == null) return list;
            float length = seg.GetLength();
            AddSwitch(graph, seg, seg.a, TrackSegment.End.A, length, list);
            AddSwitch(graph, seg, seg.b, TrackSegment.End.B, length, list);
            return list;
        }

        /// <summary>Frog and heel on <paramref name="seg"/> if it is one of the two legs of the switch at <paramref name="node"/>.</summary>
        private void AddSwitch(Graph graph, TrackSegment seg, TrackNode node, TrackSegment.End end, float length,
            List<TrackFeature> list)
        {
            if (node == null || !graph.IsSwitch(node)) return;
            if (!graph.DecodeSwitchAt(node, out _, out var normal, out var reversed)) return;
            if (seg != normal && seg != reversed) return;

            float frog = FrogDistance(node, normal, reversed);
            bool isReversed = seg == reversed;
            int keyBase = end == TrackSegment.End.A ? 0 : 2;
            Add(list, TrackFeatureKind.Frog, frog, end, length, keyBase, isReversed);
            Add(list, TrackFeatureKind.Heel, frog + HeelPastFrogM, end, length, keyBase + 1, isReversed);
        }

        private static void Add(List<TrackFeature> list, TrackFeatureKind kind, float fromNode, TrackSegment.End end,
            float length, int key, bool reversed)
        {
            float pos = end == TrackSegment.End.A ? fromNode : length - fromNode;
            if (pos <= 0f || pos >= length) return;
            list.Add(new TrackFeature(kind, pos, key, reversed));
        }

        private float FrogDistance(TrackNode node, TrackSegment normal, TrackSegment reversed)
        {
            float d;
            if (_frogByNode.TryGetValue(node.id, out d)) return d;
            d = FallbackFrogM;
            try
            {
                var approach = SwitchGeometry.MeasureRailApproach(normal, reversed);
                if (approach.Found && approach.Station > 1f) d = approach.Station;
            }
            catch (Exception e)
            {
                if (!_warnedFrog)
                {
                    _warnedFrog = true;
                    _warn?.Invoke("frog measurement failed, using " + FallbackFrogM + " m: " + e.Message);
                }
            }
            _frogByNode[node.id] = d;
            return d;
        }
    }

    /// <summary>
    /// Camera mode from the game's CameraSelector:
    /// first person on or seated in a car = Interior (with that car); orbit camera following a car or fly camera in
    /// Follow mode = Orbit; everything else (free orbit, free/track fly camera, on foot, dispatcher) = Trackside.
    /// </summary>
    internal sealed class GameCameraSource : ICameraSource
    {
        private static readonly Func<PlayerController, Car> GetRelativeCar = TryGetRelativeCar();
        private static readonly Func<CameraSelector, FlyCameraController> GetFlyCamera = TryGetFlyCamera();

        public CameraState GetState()
        {
            var cam = Camera.main;
            var p = cam != null ? cam.transform.position : Vector3.zero;
            var state = new CameraState { Mode = CameraMode.Trackside, Position = new Vec3(p.x, p.y, p.z), CurrentCarId = null };

            var sel = CameraSelector.shared;
            if (sel == null) return state;

            switch (sel.CurrentCameraIdentifier)
            {
                case CameraSelector.CameraIdentifier.FirstPerson:
                    var car = PlayerCar(sel.character);
                    if (car != null)
                    {
                        state.Mode = CameraMode.Interior;
                        state.CurrentCarId = car.id;
                    }
                    break;
                case CameraSelector.CameraIdentifier.Strategy:
                    if (sel.strategyCamera != null && sel.strategyCamera.FollowCar != null) state.Mode = CameraMode.Orbit;
                    break;
                case CameraSelector.CameraIdentifier.Fly:
                    var fly = GetFlyCamera != null ? GetFlyCamera(sel) : null;
                    if (fly != null && fly.Mode == FlyCameraMode.Follow && fly.TargetCar != null) state.Mode = CameraMode.Orbit;
                    break;
            }
            return state;
        }

        private static Car PlayerCar(PlayerController player)
        {
            if (player == null) return null;
            var character = player.character;
            if (character != null && character.IsSeated && character.Seat != null)
            {
                var seated = character.Seat.GetComponentInParent<Car>();
                if (seated != null && !seated.IsInBardo) return seated;
            }
            return GetRelativeCar != null ? GetRelativeCar(player) : null;
        }

        // Plain .NET delegates, not AccessTools.MethodDelegate: whichever 0Harmony.dll loads first is shared by every
        // mod, and MethodDelegate's overloads differ between Harmony versions (2.3.3 lacks the one newer compilers
        // bind to), which throws MissingMethodException when this class initialises.
        private static Func<PlayerController, Car> TryGetRelativeCar() =>
            OpenDelegate<Func<PlayerController, Car>>(typeof(PlayerController).GetMethod("GetRelativeCar", AnyInstance, null, Type.EmptyTypes, null));

        private static Func<CameraSelector, FlyCameraController> TryGetFlyCamera() =>
            OpenDelegate<Func<CameraSelector, FlyCameraController>>(typeof(CameraSelector).GetProperty("flyCamera", AnyInstance)?.GetGetMethod(true));

        private const System.Reflection.BindingFlags AnyInstance =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        private static T OpenDelegate<T>(System.Reflection.MethodInfo method) where T : class
        {
            if (method == null) return null;
            try { return Delegate.CreateDelegate(typeof(T), method, false) as T; }
            catch { return null; }
        }
    }
}
