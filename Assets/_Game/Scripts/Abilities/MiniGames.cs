namespace FPS
{
    /// <summary>
    /// One place every outside system asks "is this fighter tied up in a minigame?" (tic-tac-toe, ping-pong,
    /// fighting, the car race). Damage (PlayerHealth / CombatBot / TrainingBot / NetProxy), the replicated
    /// Protected flag, ability targeting, bot target picking and weapon lowering all go through here — a new
    /// minigame only has to be added to these few lines.
    /// </summary>
    public static class MiniGames
    {
        /// <summary>Frozen / carried away by a minigame: abilities can't target it, it can't be executed, bots ignore it.</summary>
        public static bool Busy(Combatant c) => c && (TicTacToe.InGame(c) || PingPong.InGame(c) || Brawl.InFight(c) || CarRace.InRace(c));

        /// <summary>Damage is swallowed (minigame players, the race winner's shield).</summary>
        public static bool Protects(Combatant c) => c && (TicTacToe.Protects(c) || PingPong.Protects(c) || Brawl.Protects(c) || CarRace.Protects(c));

        /// <summary>No shooting (bots read it through AbilityUser.BlocksShooting): in a minigame, or the race loser's penalty.</summary>
        public static bool BlocksShooting(Combatant c) => c && (PingPong.InGame(c) || Brawl.InFight(c) || CarRace.InRace(c) || CarRace.ShootBanned(c));

        /// <summary>The local player's weapon is lowered and its actions blocked.</summary>
        public static bool LowersWeapon(Combatant c) => BlocksShooting(c);
    }
}
