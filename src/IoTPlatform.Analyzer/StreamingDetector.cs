using System.Collections.Concurrent;

namespace IoTPlatform.Analyzer;

public sealed class StreamingDetector
{
    private readonly double _zThreshold;
    private readonly ConcurrentDictionary<string, WelfordState> _states = new();

    public StreamingDetector(double zThreshold = 3.0) => _zThreshold = zThreshold;

    public bool IsAnomaly(string deviceId, string sensorType, double value)
    {
        var key = $"{deviceId}:{sensorType}";
        var state = _states.GetOrAdd(key, _ => new WelfordState());
        return state.Update(value, _zThreshold);
    }

    private sealed class WelfordState
    {
        private long _count;
        private double _mean;
        private double _m2;

        public bool Update(double value, double threshold)
        {
            _count++;
            var delta = value - _mean;
            _mean += delta / _count;
            var delta2 = value - _mean;
            _m2 += delta * delta2;

            if (_count < 30)
                return false;

            var variance = _m2 / (_count - 1);
            var stddev = Math.Sqrt(variance);

            if (stddev < 1e-9)
                return false;

            return Math.Abs(value - _mean) > threshold * stddev;
        }
    }
}
