namespace SlateAi.Api.Features.Auth;

/// <summary>
/// The sign-in lockout for phones without an account (T-175): they lock after as many wrong PINs, for as long, as a
/// teacher's does, so a lock doesn't say which numbers have one. In memory (one container per server) and bounded; a
/// restart forgets them.
/// </summary>
public sealed class UnknownPhoneLocks
{
    private const int MaxPhones = 10_000;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (int Failures, DateTimeOffset? Until, DateTimeOffset At)> _phones = [];

    /// <summary>Counts one try; the lock's end while the phone is locked, else null.</summary>
    public DateTimeOffset? CountTry(string phone, DateTimeOffset now)
    {
        lock (_gate)
        {
            var (failures, until, _) = _phones.GetValueOrDefault(phone);
            if (until > now)
            {
                return until;
            }

            if (_phones.Count >= MaxPhones && !_phones.ContainsKey(phone))
            {
                // Full: forget the half that was tried longest ago.
                foreach (var old in _phones.OrderBy(p => p.Value.At).Take(MaxPhones / 2).Select(p => p.Key).ToList())
                {
                    _phones.Remove(old);
                }
            }

            failures++;
            // As for a teacher: the count restarts at zero, so a lapsed lock gives a fresh set of attempts.
            DateTimeOffset? locked = failures >= AuthEndpoints.MaxPinAttempts ? now + AuthEndpoints.PinLockout : null;
            _phones[phone] = (locked is null ? failures : 0, locked, now);
            return locked;
        }
    }
}
