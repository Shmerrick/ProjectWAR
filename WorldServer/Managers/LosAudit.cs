using System.Globalization;
using NLog;
using WorldServer.World.Objects;

namespace WorldServer.Managers
{
    /// <summary>
    /// Records the client's own line-of-sight verdict beside the server's, to logs/LOS_AUDIT_{date}.log.
    ///
    /// While a target is selected the client sends F_PLAYER_INFO about once a second, and its LOS byte
    /// is the client's verdict from its own geometry: 96 in sight, 32 out of sight. For a player who
    /// has turned the audit on with <c>.losaudit</c>, each such report is answered with the server's
    /// own <see cref="Unit.LOSHit(Unit)"/> on the region thread, and both are written with the exact
    /// positions the server held at that moment. tools/playtest/Invoke-LosClientAudit.ps1 drives a
    /// client through this and scores the log; nothing is recorded for players who have not opted in.
    ///
    /// Format: <c>{timestamp}|zone={id}|player={x},{y},{z}|target={oid}:{entry}:{x},{y},{z}|client={byte}|server={0|1}|name={name}</c>.
    /// </summary>
    public static class LosAudit
    {
        public const byte ClientVisible = 96;
        public const byte ClientHidden = 32;

        private static readonly Logger _logger = LogManager.GetLogger("LosAudit");

        /// <summary>Called from the F_PLAYER_INFO handler; does nothing unless the player opted in.</summary>
        public static void Report(Player player, ushort oid, byte clientLos)
        {
            if (player == null || !player.LosAuditEnabled || (clientLos != ClientVisible && clientLos != ClientHidden))
                return;
            player.EvtInterface.AddEvent(() => Record(player, oid, clientLos), 0, 1);
        }

        private static void Record(Player player, ushort oid, byte clientLos)
        {
            if (!_logger.IsInfoEnabled || !player.IsInWorld() || player.Region == null || player.Zone == null)
                return;
            Unit target = player.Region.GetObject(oid) as Unit;
            if (target == null || target == player || target.Zone == null || target.Zone.ZoneId != player.Zone.ZoneId)
                return;
            bool server = player.LOSHit(target);
            uint entry = 0;
            Creature creature = target as Creature;
            if (creature != null && creature.Spawn != null)
                entry = creature.Spawn.Entry;
            _logger.Info(string.Format(CultureInfo.InvariantCulture,
                "zone={0}|player={1},{2},{3}|target={4}:{5}:{6},{7},{8}|client={9}|server={10}|name={11}",
                player.Zone.ZoneId, player.X, player.Y, player.Z, oid, entry, target.X, target.Y, target.Z,
                clientLos, server ? 1 : 0, (target.Name ?? string.Empty).Replace('|', '/')));
        }
    }
}
