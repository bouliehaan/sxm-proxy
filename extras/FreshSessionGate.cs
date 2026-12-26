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

/// <summary>
/// Keeps a refused password from being sent again and again. Upstream retried
/// every ten seconds, and every request for the channel list or a stream began
/// the next round: dozens of failed logins on a real account within minutes,
/// after nothing worse than a changed password. One refusal now means an hour
/// without another attempt, then 2, 4… up to <see cref="MaxWait"/>.
/// </summary>
public sealed class LoginHold
{
    public static readonly TimeSpan FirstWait = TimeSpan.FromHours(1);
    public static readonly TimeSpan MaxWait = TimeSpan.FromHours(24);

    private readonly object _gate = new();
    private DateTimeOffset _until = DateTimeOffset.MinValue;
    private TimeSpan _wait = FirstWait;

    /// <summary>Records a refusal and returns when the next attempt is allowed.</summary>
    public DateTimeOffset Refused(DateTimeOffset now)
    {
        lock (_gate)
        {
            _until = now + _wait;
            _wait = _wait * 2 > MaxWait ? MaxWait : _wait * 2;
            return _until;
        }
    }

    public void Accepted()
    {
        lock (_gate)
        {
            _until = DateTimeOffset.MinValue;
            _wait = FirstWait;
        }
    }

    public void ThrowIfHeld(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (now < _until)
            {
                throw new InvalidOperationException($"SiriusXM refused the username or password; not trying again before {_until:u}.");
            }
        }
    }
}
