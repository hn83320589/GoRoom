using System.Globalization;
using GoRoom.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace GoRoom.Server.Play;

/// <summary>大廳與約局。約局只存在記憶體中，伺服器重新啟動即失效。</summary>
public sealed class LobbyService(
    MemberDirectory members,
    PresenceTracker presence,
    GameRegistry games,
    LobbyNotifier notifier,
    IHubContext<GoHub, IGoClient> hub,
    TimeProvider time,
    ILogger<LobbyService> logger) : IDisposable
{
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, Invite> _invites = [];
    private readonly Outbox _outbox = new(logger);

    public LobbySnapshot GetSnapshot() => new(
        [.. members.All.Select(member => new LobbyMember(
            member.Id,
            member.Name,
            presence.IsOnline(member.Id),
            games.FindByPlayer(member.Id)?.Info.Id))],
        [.. games.All().Select(room => room.Info)]);

    public async Task<SessionDto> GetSessionAsync(PlayerDto me)
    {
        await _gate.WaitAsync();
        try
        {
            return new SessionDto(me, games.FindByPlayer(me.Id)?.Info.Id, InvitesOf(me.Id));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CommandResult> SendInviteAsync(PlayerDto from, int toUserId, InviteOptions options)
    {
        if (InviteRules.Validate(options) is { } problem)
        {
            return new CommandResult(false, "InvalidInvite", problem);
        }

        if (members.Find(toUserId) is not { } to || toUserId == from.Id)
        {
            return new CommandResult(false, "InvalidOpponent", "找不到這位對手");
        }

        await _gate.WaitAsync();
        try
        {
            if (_invites.Values.Any(invite => invite.From.Id == from.Id))
            {
                return new CommandResult(false, "InvitePending", "你已有一張等待回應的約局");
            }

            if (CheckAvailable(from, to) is { } unavailable)
            {
                return unavailable;
            }

            var id = Guid.NewGuid();
            _invites.Add(id, new Invite(
                id,
                from,
                to,
                options,
                time.GetTimestamp(),
                time.CreateTimer(_ => _ = ExpireAsync(id), null, InviteLifetime, Timeout.InfiniteTimeSpan)));
            PostInvites(from.Id, to.Id);
            return CommandResult.Success;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CommandResult> RespondInviteAsync(PlayerDto me, Guid inviteId, bool accept)
    {
        await _gate.WaitAsync();
        try
        {
            if (!_invites.TryGetValue(inviteId, out var invite) || invite.To.Id != me.Id || IsExpired(invite))
            {
                return new CommandResult(false, "InviteNotFound", "這張約局已經失效");
            }

            if (!accept)
            {
                Close(invite, InviteCloseReason.Declined);
                return CommandResult.Success;
            }

            // 發出後狀況可能已改變，接受當下必須重新檢查。
            if (CheckAvailable(invite.From, invite.To) is { } unavailable)
            {
                return unavailable;
            }

            var inviterIsBlack = invite.Options.Color switch
            {
                ColorChoice.Black => true,
                ColorChoice.White => false,
                _ => Random.Shared.Next(2) == 0,
            };
            var (black, white) = inviterIsBlack ? (invite.From, invite.To) : (invite.To, invite.From);
            var room = await games.CreateAsync(black, white, InviteRules.ToSettings(invite.Options));

            Close(invite, InviteCloseReason.Accepted);
            foreach (var other in _invites.Values.Where(other => other.Involves(black.Id) || other.Involves(white.Id)).ToList())
            {
                Close(other, InviteCloseReason.Cancelled);
            }

            _outbox.Post(() => hub.Clients.Users(ToUserIds(black.Id, white.Id)).GameStarted(room.Info.Id));
            notifier.MarkChanged();
            return CommandResult.Success;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CommandResult> CancelInviteAsync(PlayerDto me, Guid inviteId)
    {
        await _gate.WaitAsync();
        try
        {
            if (_invites.TryGetValue(inviteId, out var invite) && invite.From.Id == me.Id)
            {
                Close(invite, InviteCloseReason.Cancelled);
            }

            return CommandResult.Success;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        foreach (var invite in _invites.Values)
        {
            invite.Timer.Dispose();
        }

        _outbox.Complete();
        _gate.Dispose();
    }

    private async Task ExpireAsync(Guid inviteId)
    {
        try
        {
            await _gate.WaitAsync();
            try
            {
                if (_invites.TryGetValue(inviteId, out var invite))
                {
                    Close(invite, InviteCloseReason.Expired);
                }
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "約局 {InviteId} 逾時處理失敗。", inviteId);
        }
    }

    private CommandResult? CheckAvailable(PlayerDto from, PlayerDto to)
    {
        foreach (var player in new[] { from, to })
        {
            if (games.FindByPlayer(player.Id) is not null)
            {
                return new CommandResult(false, "AlreadyPlaying", $"{player.Name}正在對局中");
            }

            if (!presence.IsOnline(player.Id))
            {
                return new CommandResult(false, "Offline", $"{player.Name}目前不在線上");
            }
        }

        return null;
    }

    private void Close(Invite invite, InviteCloseReason reason)
    {
        _invites.Remove(invite.Id);
        invite.Timer.Dispose();
        var closed = new InviteClosed(invite.Id, invite.From, invite.To, reason);
        _outbox.Post(() => hub.Clients.Users(ToUserIds(invite.From.Id, invite.To.Id)).InviteClosed(closed));
        PostInvites(invite.From.Id, invite.To.Id);
    }

    private void PostInvites(params int[] userIds)
    {
        foreach (var userId in userIds)
        {
            var invites = InvitesOf(userId);
            _outbox.Post(() => hub.Clients.User(ToUserId(userId)).InvitesChanged(invites));
        }
    }

    private IReadOnlyList<InviteDto> InvitesOf(int userId) =>
        [.. _invites.Values.Where(invite => invite.Involves(userId)).Select(invite => new InviteDto(
            invite.Id,
            invite.From,
            invite.To,
            invite.Options,
            (long)Math.Max(0, (InviteLifetime - time.GetElapsedTime(invite.CreatedAt)).TotalMilliseconds)))];

    private bool IsExpired(Invite invite) => time.GetElapsedTime(invite.CreatedAt) >= InviteLifetime;

    private static string ToUserId(int userId) => userId.ToString(CultureInfo.InvariantCulture);

    private static string[] ToUserIds(params int[] userIds) => [.. userIds.Select(ToUserId)];

    private sealed record Invite(
        Guid Id,
        PlayerDto From,
        PlayerDto To,
        InviteOptions Options,
        long CreatedAt,
        ITimer Timer)
    {
        public bool Involves(int userId) => From.Id == userId || To.Id == userId;
    }
}
