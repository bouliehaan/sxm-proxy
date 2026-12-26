using System;

namespace SXMPlayer;

/// <summary>
/// Decides when a wedged stream may ask SiriusXM for a brand-new session.
/// <para>
/// A stream whose primary and secondary URLs are both stale only comes back
/// with a new login. Doing that on every failure would hammer the login
/// endpoint during an outage, which is what gets an account flagged, so
/// attempts are spaced out: one right away, then 1, 2, 4… minutes apart up to
/// <see cref="MaxWait"/>. The first segment that plays resets it.
/// </para>
/// </summary>
public sealed class FreshSessionGate
{
    public static readonly TimeSpan FirstWait = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(30);

    private readonly object _gate = new();
    private bool _wanted;
    private DateTimeOffset _notBefore = DateTimeOffset.MinValue;
    private TimeSpan _wait = FirstWait;

    /// <summary>Records that only a new session will bring the audio back.</summary>
    public void Request()
    {
        lock (_gate)
        {
            _wanted = true;
        }
    }

    /// <summary>
    /// True when a new session is wanted and may be opened now. The request
    /// stays pending while the answer is "not yet".
    /// </summary>
    public bool TryTake(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_wanted || now < _notBefore)
            {
                return false;
            }

            _wanted = false;
            _notBefore = now + _wait;
            _wait = _wait * 2 > MaxWait ? MaxWait : _wait * 2;
            return true;
        }
    }

    /// <summary>Audio is flowing: forget the request and the back-off.</summary>
    public void Succeeded()
    {
        lock (_gate)
        {
            _wanted = false;
            _wait = FirstWait;
        }
    }
}
