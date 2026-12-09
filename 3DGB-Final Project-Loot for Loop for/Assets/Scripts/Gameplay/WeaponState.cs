using System;

// One Tick can emit at most one shot. A slow frame never compresses a burst into a single frame.
public sealed class WeaponState
{
    public WeaponDefinition Definition { get; }
    public bool PlayerOwned { get; }
    public int Capacity => PlayerOwned ? NpcLevelRewards.MagazineCapacity(Definition) : Definition.Capacity;
    float ReloadMultiplier => PlayerOwned ? NpcLevelRewards.ReloadMultiplier : 1f;
    public int Loaded { get; private set; }
    // The pocket inventory is the only reserve: no separate or cached ammo counter.
    LootInventory pockets;
    public int Reserve => pockets.Count(Definition.ammunition);
    public int BurstRemaining { get; private set; }
    public bool IsReloading { get; private set; }
    public float ReloadDue { get; private set; }
    public float ReloadStartedAt { get; private set; }
    public float ReloadProgress(float now) => IsReloading ? Math.Clamp((now - ReloadStartedAt) / Math.Max(.001f, ReloadDue - ReloadStartedAt), 0, 1) : 0;
    public float ReloadRemaining(float now) => IsReloading ? Math.Max(0, ReloadDue - now) : 0;
    public float LastShotTime { get; private set; } = float.NegativeInfinity;
    public int TotalShots { get; private set; }
    public int TotalPellets => TotalShots * Definition.Pellets;
    float nextShot;

    // playerOwned: the 무기점 level rewards (reload speed, bigger magazine) apply. Enemy guns are not player-owned.
    public WeaponState(WeaponDefinition definition, LootInventory pockets, int loaded = -1, bool playerOwned = false)
    {
        Definition = definition ? definition : throw new ArgumentNullException(nameof(definition));
        this.pockets = pockets ?? throw new ArgumentNullException(nameof(pockets));
        PlayerOwned = playerOwned;
        Loaded = loaded < 0 ? Capacity : Math.Min(loaded, Capacity);
    }

    public void BindPockets(LootInventory source)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (source == pockets) return;
        pockets = source; IsReloading = false; BurstRemaining = 0;
    }

    public bool StartReload(float now)
    {
        if (IsReloading || BurstRemaining > 0 || Loaded >= Capacity || Reserve == 0) return false;
        IsReloading = true;
        ReloadStartedAt = now;
        ReloadDue = now + Math.Max(.05f, Definition.reloadSeconds * ReloadMultiplier) +
            (Definition.kind == WeaponKind.Shotgun ? Math.Max(0, Definition.shellReloadStartSeconds) : 0);
        return true;
    }
    public void CancelActions(float now)
    {
        if (BurstRemaining > 0) nextShot = Math.Max(nextShot, now + Definition.burstCooldown);
        BurstRemaining = 0; IsReloading = false;
    }
    public bool Tick(float now, bool pressed, bool held, bool reload, bool consumeAmmunition = true)
    {
        // Hideout practice never spends reserve ammo, even if reload was requested.
        if (!consumeAmmunition) { IsReloading = false; reload = false; }
        if (IsReloading && now >= ReloadDue)
        {
            int amount = Definition.kind == WeaponKind.Shotgun ? 1 : Capacity - Loaded;
            // Deduct at completion (one shell at a time for shotguns). Cancellation never spends ammo.
            Loaded += pockets.RemoveItem(Definition.ammunition, amount);
            IsReloading = Definition.kind == WeaponKind.Shotgun && Loaded < Capacity && Reserve > 0;
            if (IsReloading)
            {
                ReloadStartedAt = now;
                ReloadDue = now + Math.Max(.05f, Definition.reloadSeconds * ReloadMultiplier);
            }
        }
        if (IsReloading && Definition.kind == WeaponKind.Shotgun && pressed && Loaded > 0)
            IsReloading = false;
        if (IsReloading) return false;
        if (reload && StartReload(now)) return false;
        if (now < nextShot) return false;
        if (Definition.kind == WeaponKind.Rifle && pressed && BurstRemaining == 0 && (Loaded > 0 || !consumeAmmunition))
            BurstRemaining = consumeAmmunition ? Math.Min(3, Loaded) : 3;
        bool wantsShot = Definition.kind == WeaponKind.Rifle ? BurstRemaining > 0 :
            Definition.kind == WeaponKind.SubmachineGun ? held : pressed;
        if (!wantsShot || (consumeAmmunition && Loaded <= 0)) { if (consumeAmmunition && Loaded == 0) BurstRemaining = 0; return false; }
        if (consumeAmmunition) Loaded--;
        TotalShots++; LastShotTime = now;
        if (BurstRemaining > 0) BurstRemaining--;
        nextShot = now + Math.Max(.02f, Definition.shotInterval);
        if (Definition.kind == WeaponKind.Rifle && BurstRemaining == 0)
            nextShot = now + Math.Max(Definition.shotInterval, Definition.burstCooldown);
        return true;
    }
}
