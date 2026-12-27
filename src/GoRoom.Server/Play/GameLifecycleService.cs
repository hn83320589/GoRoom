namespace GoRoom.Server.Play;

/// <summary>
/// 每秒記錄進行中對局的時間量，並在伺服器關閉的當下存入精確值。
/// </summary>
public sealed class GameLifecycleService(
    GameRegistry games,
    IHostApplicationLifetime lifetime,
    TimeProvider time,
    ILogger<GameLifecycleService> logger) : BackgroundService
{
    private static readonly TimeSpan CheckpointInterval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 同步等待：必須在伺服器開始切斷連線前就凍結時間，不能等到各服務依序停止。
        lifetime.ApplicationStopping.Register(() => FreezeAsync().GetAwaiter().GetResult());

        using var timer = new PeriodicTimer(CheckpointInterval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await CheckpointAsync();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 正常關閉。
        }
    }

    private async Task CheckpointAsync()
    {
        try
        {
            await games.CheckpointAsync();
        }
        catch (Exception exception)
        {
            // 下一秒會再試一次；若持續失敗，重啟時最多損失到上次成功的時間點。
            logger.LogError(exception, "記錄對局時間失敗。");
        }
    }

    private async Task FreezeAsync()
    {
        try
        {
            await games.CheckpointAsync(freeze: true);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "關閉前保存對局時間失敗，重啟後將使用最近一次的每秒紀錄。");
        }
    }
}
