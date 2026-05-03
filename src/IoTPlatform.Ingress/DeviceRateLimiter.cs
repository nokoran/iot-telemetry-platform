using System.Collections.Concurrent;

namespace IoTPlatform.Ingress;

public sealed class DeviceRateLimiter
{
    private readonly int _maxPerSecond;
    private readonly ConcurrentDictionary<string, Bucket> _buckets = new();

    public DeviceRateLimiter(int maxPerSecond) => _maxPerSecond = maxPerSecond;

    public bool TryAcquire(string deviceId)
    {
        var bucket = _buckets.GetOrAdd(deviceId, _ => new Bucket(_maxPerSecond));
        return bucket.TryConsume();
    }

    private sealed class Bucket
    {
        private readonly int _capacity;
        private double _tokens;
        private long _lastRefillMs;
        private readonly object _lock = new();

        public Bucket(int capacity)
        {
            _capacity = capacity;
            _tokens = capacity;
            _lastRefillMs = Environment.TickCount64;
        }

        public bool TryConsume()
        {
            lock (_lock)
            {
                Refill();
                if (_tokens >= 1.0)
                {
                    _tokens -= 1.0;
                    return true;
                }
                return false;
            }
        }

        private void Refill()
        {
            var now = Environment.TickCount64;
            var elapsedSeconds = (now - _lastRefillMs) / 1000.0;
            _tokens = Math.Min(_capacity, _tokens + elapsedSeconds * _capacity);
            _lastRefillMs = now;
        }
    }
}
