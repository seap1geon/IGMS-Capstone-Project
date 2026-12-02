using System.Collections.Concurrent;
using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using IGMS.Domain.Entities;
using IGMS.Infrastructure.Services;
using IGMS.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

static class SqlServerChecks
{
    public static async Task RunAsync()
    {
        var databaseName = "IGMS_IrrigationChecks_" + Guid.NewGuid().ToString("N");
        // Deliberately not read from appsettings, environment or CLI: never run against Somee/business data.
        var connection = new SqlConnectionStringBuilder
        {
            DataSource = "localhost", InitialCatalog = databaseName, IntegratedSecurity = true,
            Encrypt = true, TrustServerCertificate = true, Pooling = false, ConnectTimeout = 5,
            ApplicationName = "IGMS isolated irrigation QA"
        };
        if (connection.DataSource != "localhost" || !Guid.TryParseExact(databaseName["IGMS_IrrigationChecks_".Length..], "N", out _))
            throw new InvalidOperationException("Unsafe QA target.");
        var dbOptions = new DbContextOptionsBuilder<IGMSDbContext>().UseSqlServer(connection.ConnectionString).Options;
        IGMSDbContext Db() => new(dbOptions);
        var clock = new SqlClock();
        var broker = new SqlRecordingMqtt();
        var settings = Options.Create(new IrrigationOptions { AllowStartCommands = true });
        IrrigationCommandService Service(IGMSDbContext db) => new(db, broker, settings, clock, NullLogger<IrrigationCommandService>.Instance);
        var stamp = Guid.NewGuid().ToString("N");
        var actor = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "qa-manager"), new Claim(ClaimTypes.Role, "FarmManager"),
            new Claim("garden_id", "7"), new Claim("security_stamp", stamp)
        }, "qa"));
        var checks = 0;
        var passed = new List<string>();
        var allPassed = false;
        void Check(bool valid, string label)
        {
            if (!valid) throw new Exception("SQL FAIL: " + label);
            checks++; passed.Add(label); Console.WriteLine("SQL PASS: " + label);
        }
        IrrigationRequest On(string device) => new(4, device, 1, "ON", 10);
        IrrigationRequest Off(string device) => On(device) with { Action = "OFF", DurationSec = 1 };
        async Task<IrrigationResult> Submit(IrrigationRequest request, string? key = null)
        {
            await using var db = Db();
            return await Service(db).SubmitAsync(actor, request, key);
        }
        CommandAckDto Ack(string id) => new() { CommandId = id, RelayId = 1, Status = "SUCCESS", ExecutedAt = clock.GetUtcNow().UtcDateTime };
        async Task<bool> Acknowledge(string device, CommandAckDto ack)
        {
            await using var db = Db();
            return await Service(db).HandleAckAsync($"igms/actuator/4/{device}/ack", ack);
        }
        async Task<IrrigationCommandLog> Row(string id)
        {
            await using var db = Db();
            return await db.IrrigationCommandLogs.AsNoTracking().SingleAsync(c => c.CommandId == id);
        }
        async Task<int> Count(string device)
        {
            await using var db = Db();
            return await db.IrrigationCommandLogs.CountAsync(c => c.DeviceId == device);
        }
        Console.WriteLine($"SQL QA target: localhost / {databaseName}; Windows authentication, recording MQTT only.");
        try
        {
            await using (var seed = Db())
            {
                // Match production schema through committed migrations, not EnsureCreated.
                await seed.Database.MigrateAsync();
                await seed.Database.OpenConnectionAsync();
                await seed.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT [Gardens] ON");
                var roleId = await seed.Roles.Where(r => r.Name == "FarmManager").Select(r => r.Id).SingleAsync();
                seed.Users.Add(new ApplicationUser { Id = "qa-manager", UserName = "qa-manager", SecurityStamp = stamp, IsActive = true, AssignedGardenId = 4 });
                seed.UserRoles.Add(new IdentityUserRole<string> { UserId = "qa-manager", RoleId = roleId });
                seed.Gardens.AddRange(new Garden { Id = 4, Name = "Isolated QA", CreatedBy = "qa-manager" }, new Garden { Id = 7, Name = "Other", CreatedBy = "other" });
                foreach (var code in new[] { "QA_REPLAY", "QA_ON", "QA_ACK", "QA_TIMEOUT", "QA_FAILURE", "QA_RACE", "QA_KEY_A", "QA_KEY_B", "QA_HELD", "QA_REASSIGN" })
                    seed.Devices.Add(new Device { DeviceCode = code, GardenId = 4, Status = "Active", DeviceType = "Actuator" });
                await seed.SaveChangesAsync();
                await seed.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT [Gardens] OFF");
            }
            Check(true, "Fresh QA database created on verified localhost SQL Server");
            var key = Guid.NewGuid().ToString();
            var calls = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Submit(Off("QA_REPLAY"), key)));
            Check(calls.Count(r => r.StatusCode == 202) == 1 && calls.Count(r => r.StatusCode == 200) == 7, "8 concurrent same-key requests reserve once");
            Check(calls.Select(r => r.Command?.CommandId).Distinct().Count() == 1, "Concurrent replay returns same command identity");
            Check(calls.All(r => r.Command?.SentAt.Kind == DateTimeKind.Utc), "Status timestamps retain UTC after SQL round-trip");
            Check(await Count("QA_REPLAY") == 1 && broker.Count("QA_REPLAY") == 1, "Replay writes one row and publishes once across DbContexts");
            Check((await Submit(Off("QA_REPLAY") with { Action = "ON", DurationSec = 10 }, key)).StatusCode == 409, "Changed payload cannot reuse committed key");

            calls = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Submit(On("QA_ON"), Guid.NewGuid().ToString())));
            Check(calls.Count(r => r.StatusCode == 202) == 1 && calls.Count(r => r.StatusCode == 409) == 7, "8 concurrent ON requests serialize at relay lock");
            Check(await Count("QA_ON") == 1 && broker.Count("QA_ON") == 1, "Relay contention never double-publishes ON");
            Check((await Submit(Off("QA_ON"))).StatusCode == 202, "OFF remains available with pending ON");

            key = Guid.NewGuid().ToString();
            calls = await Task.WhenAll(Submit(Off("QA_KEY_A"), key), Submit(Off("QA_KEY_B"), key));
            Check(calls.Count(r => r.StatusCode == 202) == 1 && calls.Count(r => r.StatusCode == 409) == 1, "Same key across different relays/devices cannot bypass key lock");

            var sent = await Submit(Off("QA_ACK"));
            var id = sent.Command!.CommandId;
            var acknowledgements = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Acknowledge("QA_ACK", Ack(id))));
            Check(acknowledgements.Count(a => a) == 1, "Concurrent duplicate ACK updates only once");
            Check((await Row(id)).Status == "Acknowledged", "SQL stores device acknowledgement, not completion");
            await using (var db = Db())
                Check((await Service(db).GetAsync(actor, id)).Command!.AcknowledgedAt?.Kind == DateTimeKind.Utc,
                    "ACK timestamp retains UTC after SQL round-trip");
            await using (var db = Db())
                Check(await db.AdminAuditLogs.CountAsync(a => a.Description.Contains("ACK " + id + ":")) == 1, "Only accepted ACK writes audit");
            Check(!await Acknowledge("QA_ON", Ack(id)), "Cross-device ACK rejected by SQL predicate");

            sent = await Submit(On("QA_TIMEOUT")); id = sent.Command!.CommandId;
            clock.Advance(31);
            await using (var db = Db()) Check(await Service(db).ExpireAsync() > 0, "Real SQL timeout sweep expires lost ACK");
            Check((await Row(id)).Status == "TIMEOUT", "Timeout persisted on SQL Server");
            Check(!await Acknowledge("QA_TIMEOUT", Ack(id)), "Late ACK cannot overwrite SQL timeout");
            Check((await Submit(On("QA_TIMEOUT"))).StatusCode == 409, "Timeout does not permit overlapping ON inside conservative window");
            Check((await Submit(Off("QA_TIMEOUT"))).StatusCode == 202, "OFF available after lost ACK");

            broker.Fail = true;
            key = Guid.NewGuid().ToString();
            sent = await Submit(Off("QA_FAILURE"), key); id = sent.Command!.CommandId;
            broker.Fail = false;
            Check(sent.StatusCode == 503 && (await Row(id)).Status == "DeliveryUnknown", "SQL persists uncertain delivery after MQTT exception");
            var before = broker.Attempts;
            Check((await Submit(Off("QA_FAILURE"), key)).StatusCode == 200 && broker.Attempts == before, "Retry after transport exception never republishes");
            Check(await Acknowledge("QA_FAILURE", Ack(id)), "Timely ACK resolves uncertain delivery on SQL");

            // A device ACK can arrive before PublishAsync throws. It must not be downgraded.
            broker.BeforeFailure = async command => await Acknowledge("QA_RACE", Ack(command.CommandId));
            broker.Fail = true;
            sent = await Submit(Off("QA_RACE"));
            broker.Fail = false; broker.BeforeFailure = null;
            Check(sent.Command!.Status == "Acknowledged", "ACK winning publish-failure race is never downgraded");

            // Hold exactly the production lock key in a separate connection/transaction.
            await using (var holder = Db())
            await using (var transaction = await holder.Database.BeginTransactionAsync())
            {
                var lockName = "relay:4:QA_HELD:1";
                await holder.Database.ExecuteSqlInterpolatedAsync($"EXEC sys.sp_getapplock @Resource={lockName}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000;");
                before = broker.Attempts;
                var waiting = Submit(Off("QA_HELD"));
                await Task.Delay(250);
                Check(!waiting.IsCompleted, "Second connection waits for transaction-owned SQL lock");
                await transaction.CommitAsync();
                Check((await waiting).StatusCode == 202 && broker.Attempts == before + 1, "Lock released on commit permits one publish");
            }

            // Exercise the app-lock/audit path without db_owner or a password-bearing login.
            await using (var setup = Db())
                await setup.Database.ExecuteSqlRawAsync("CREATE USER [qa_app] WITHOUT LOGIN; GRANT SELECT, INSERT, UPDATE ON SCHEMA::dbo TO [qa_app];");
            await using (var appUser = Db())
            {
                await appUser.Database.OpenConnectionAsync();
                await appUser.Database.ExecuteSqlRawAsync("EXECUTE AS USER = N'qa_app';");
                try
                {
                    Check(await appUser.Database.SqlQueryRaw<int>("SELECT IS_MEMBER('db_owner') AS [Value]").SingleAsync() == 0,
                        "QA app user is not db_owner");
                    Check((await Service(appUser).SubmitAsync(actor, Off("QA_HELD"), Guid.NewGuid().ToString())).StatusCode == 202,
                        "Data-only SQL user can reserve app lock, save audit and submit command");
                }
                finally { await appUser.Database.ExecuteSqlRawAsync("REVERT;"); }
            }

            await using (var update = Db())
                await update.Users.Where(u => u.Id == "qa-manager").ExecuteUpdateAsync(s => s.SetProperty(u => u.AssignedGardenId, 7));
            // Owned garden still allowed for manager; removing ownership revokes access too.
            await using (var update = Db())
                await update.Gardens.Where(g => g.Id == 4).ExecuteUpdateAsync(s => s.SetProperty(g => g.CreatedBy, "other"));
            Check((await Submit(Off("QA_REASSIGN"))).StatusCode == 403, "SQL live ownership/assignment revocation rejects stale claim");
            await using (var db = Db())
                Check((await Service(db).GetAsync(actor, id)).StatusCode == 404, "SQL status lookup respects revoked resource access");
            Console.WriteLine($"PASS: {checks} SQL Server checks; all MQTT operations recorded locally.");
            allPassed = true;
        }
        finally
        {
            // Only the generated database on localhost can ever be deleted by this runner.
            await using var cleanup = Db();
            await cleanup.Database.EnsureDeletedAsync();
            Console.WriteLine($"CLEANUP: removed isolated QA database {databaseName}.");
            Directory.CreateDirectory("artifacts/b2-sql");
            await File.WriteAllTextAsync("artifacts/b2-sql/result.json", System.Text.Json.JsonSerializer.Serialize(new
            {
                checkedAtUtc = DateTime.UtcNow, server = "localhost", database = databaseName, checks, passed, success = allPassed,
                databaseRemoved = true, transport = "recording MQTT double; no real broker/hardware"
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }
}

sealed class SqlClock : TimeProvider
{
    private DateTimeOffset current = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => current;
    public void Advance(int seconds) => current = current.AddSeconds(seconds);
}
sealed class SqlRecordingMqtt : IMqttService
{
    private readonly ConcurrentQueue<(string Device, IrrigationCommandDto Command)> messages = new();
    private int attempts;
    public int Attempts => attempts;
    public bool Fail { get; set; }
    public Func<IrrigationCommandDto, Task>? BeforeFailure { get; set; }
    public int Count(string device) => messages.Count(m => m.Device == device);
    public async Task PublishIrrigationCommandAsync(int gardenId, string deviceId, IrrigationCommandDto command, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref attempts);
        if (BeforeFailure is not null) await BeforeFailure(command);
        if (Fail) throw new IOException("QA transport uncertainty");
        messages.Enqueue((deviceId, command));
    }
    public Task PublishDeviceConfigAsync(int gardenId, string deviceId, object config, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
