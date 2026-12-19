using System;
using System.Collections.Generic;

namespace DynamicTrackAcoustics.Core
{
    /// <summary>The group an axle plays its joint sequence in: a truck, or two trucks close together.</summary>
    public readonly struct AxleGroup
    {
        /// <summary>First axle of the group in train order: identifies the group.</summary>
        public readonly AxleKey Key;
        public readonly int Size;

        public AxleGroup(AxleKey key, int size)
        {
            Key = key;
            Size = size;
        }
    }

    /// <summary>
    /// Groups every axle of every train for the joint sequences. Axles of one car with the same AxleSnapshot.Truck,
    /// each closer than BogieMaxGapM to the previous, form a truck; a steam locomotive's rigid driver group is one
    /// truck whatever its spacing. Two neighbouring two-axle trucks whose facing axles are closer than PairMaxGapM (the
    /// coupled ends of two cars, or the two trucks of a short car) form a pair, which plays a, b, c, d. Any other truck
    /// plays on its own: two axles a, b; three a, b, c; a rigid group of four a, b, c, d, of five a, b, b, c, d or
    /// a, b, c, c, d (see <see cref="SampleSet.LetterAt"/>).
    /// </summary>
    public sealed class AxleGroups
    {
        private struct Entry
        {
            public CarSnapshot Car;
            public int Axle;
        }

        private readonly Dictionary<AxleKey, AxleGroup> _groups = new Dictionary<AxleKey, AxleGroup>();
        private readonly Dictionary<string, List<CarSnapshot>> _trains = new Dictionary<string, List<CarSnapshot>>(StringComparer.Ordinal);
        private readonly List<Entry> _axles = new List<Entry>();
        private readonly List<int> _truckStarts = new List<int>();
        private readonly Stack<List<CarSnapshot>> _spareLists = new Stack<List<CarSnapshot>>();

        private readonly Dictionary<string, int> _largest = new Dictionary<string, int>(StringComparer.Ordinal);

        public bool TryGet(AxleKey axle, out AxleGroup group) => _groups.TryGetValue(axle, out group);

        /// <summary>Size of the largest group with an axle on this car (its main group: drivers, or a truck pair); 0 if none.</summary>
        public int Largest(string carId)
        {
            int n;
            return carId != null && _largest.TryGetValue(carId, out n) ? n : 0;
        }

        public int Count => _groups.Count;

        public void Build(IReadOnlyList<CarSnapshot> cars, SequenceSettings s)
        {
            _groups.Clear();
            _largest.Clear();
            foreach (var list in _trains.Values) { list.Clear(); _spareLists.Push(list); }
            _trains.Clear();

            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                if (c == null || c.Id == null || c.Axles.Count == 0) continue;
                string train = c.TrainId ?? c.Id;
                List<CarSnapshot> list;
                if (!_trains.TryGetValue(train, out list))
                {
                    list = _spareLists.Count > 0 ? _spareLists.Pop() : new List<CarSnapshot>();
                    _trains[train] = list;
                }
                list.Add(c);
            }

            foreach (var list in _trains.Values)
            {
                list.Sort((a, b) => a.IndexInTrain.CompareTo(b.IndexInTrain));
                BuildTrain(list, s);
            }
        }

        private void BuildTrain(List<CarSnapshot> cars, SequenceSettings s)
        {
            // Axles in train order: each car's axles run from the end facing the previous car.
            _axles.Clear();
            for (int c = 0; c < cars.Count; c++)
            {
                var car = cars[c];
                int n = car.Axles.Count;
                bool reverse;
                if (c > 0)
                {
                    var prev = _axles[_axles.Count - 1];
                    var p = prev.Car.Axles[prev.Axle].WorldPosition;
                    reverse = Vec3.Distance(car.Axles[n - 1].WorldPosition, p) < Vec3.Distance(car.Axles[0].WorldPosition, p);
                }
                else if (cars.Count > 1)
                {
                    var next = cars[1].Position;
                    reverse = Vec3.Distance(car.Axles[0].WorldPosition, next) < Vec3.Distance(car.Axles[n - 1].WorldPosition, next);
                }
                else reverse = false;
                for (int k = 0; k < n; k++) _axles.Add(new Entry { Car = car, Axle = reverse ? n - 1 - k : k });
            }

            // Trucks: runs of axles of one car, each within BogieMaxGapM of the previous one.
            _truckStarts.Clear();
            for (int i = 0; i < _axles.Count; i++)
            {
                if (i == 0 || NewTruck(i - 1, i, s)) _truckStarts.Add(i);
            }
            _truckStarts.Add(_axles.Count);

            int t = 0;
            int trucks = _truckStarts.Count - 1;
            while (t < trucks)
            {
                int start = _truckStarts[t];
                int end = _truckStarts[t + 1];
                if (t + 1 < trucks && end - start == 2 && _truckStarts[t + 2] - end == 2 && Gap(end - 1, end) <= s.PairMaxGapM)
                {
                    int pairEnd = _truckStarts[t + 2];
                    Assign(start, pairEnd);
                    t += 2;
                }
                else
                {
                    Assign(start, end);
                    t += 1;
                }
            }
        }

        private bool NewTruck(int a, int b, SequenceSettings s)
        {
            var car = _axles[a].Car;
            if (_axles[b].Car != car) return true;
            int ta = car.Axles[_axles[a].Axle].Truck, tb = car.Axles[_axles[b].Axle].Truck;
            if (ta != tb) return true;
            if (car.RigidDrivers && ta >= 0) return false; // the driver group, one rigid frame
            return Gap(a, b) > s.BogieMaxGapM;
        }

        private float Gap(int a, int b) =>
            Vec3.Distance(_axles[a].Car.Axles[_axles[a].Axle].WorldPosition, _axles[b].Car.Axles[_axles[b].Axle].WorldPosition);

        private void Assign(int start, int end)
        {
            var first = _axles[start];
            var group = new AxleGroup(new AxleKey(first.Car.Id, first.Axle), end - start);
            for (int i = start; i < end; i++)
            {
                string id = _axles[i].Car.Id;
                _groups[new AxleKey(id, _axles[i].Axle)] = group;
                int n;
                if (!_largest.TryGetValue(id, out n) || n < group.Size) _largest[id] = group.Size;
            }
        }
    }
}
