// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Players;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.Minds;

// TransferTo вешает сессию на новую сущность и только потом привязывает к ней ум.
// PlayerAttachedEvent приходит между этими шагами, и обработчик может увести ум в другое
// тело: так каторга выдаёт тело заключённому. Внешний TransferTo не должен перетирать
// этот перенос: иначе отцепленная сущность остаётся с умом, а её удаление снова поднимает
// призрака (бесконечная очередь удалений, watchdog убивает сервер).
public sealed partial class MindTests
{
    public sealed class NestedTransferTestSystem : EntitySystem
    {
        [Dependency] private readonly SharedMindSystem _mind = default!;

        public bool Armed;
        public EntityUid Trigger;
        public EntityUid Redirect;
        public EntityUid MindId;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        }

        private void OnPlayerAttached(PlayerAttachedEvent args)
        {
            if (!Armed || args.Entity != Trigger)
                return;

            // Снимаем наводку до вложенного переноса, иначе он зациклится сам на себе.
            Armed = false;
            _mind.TransferTo(MindId, Redirect);
        }
    }

    [Test]
    public async Task TestTransferToKeepsNestedTransfer()
    {
        await using var pair = await SetupPair();
        var server = pair.Server;
        var entMan = server.EntMan;
        var player = server.PlayerMan.Sessions.Single();
        var mindSystem = server.System<SharedMindSystem>();
        var testSystem = server.System<NestedTransferTestSystem>();

        EntityUid mindId = default!;
        EntityUid attachTarget = default;
        EntityUid redirect = default;

        await server.WaitPost(() =>
        {
            mindId = player.ContentData()!.Mind!.Value;
            attachTarget = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            redirect = entMan.SpawnEntity(null, MapCoordinates.Nullspace);

            testSystem.MindId = mindId;
            testSystem.Redirect = redirect;
            testSystem.Trigger = attachTarget;
            testSystem.Armed = true;

            mindSystem.TransferTo(mindId, attachTarget);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var mind = entMan.GetComponent<MindComponent>(mindId);
            Assert.Multiple(() =>
            {
                Assert.That(mind.OwnedEntity, Is.EqualTo(redirect),
                    "Внешний TransferTo перетёр перенос ума из PlayerAttachedEvent.");
                Assert.That(entMan.GetComponent<MindContainerComponent>(attachTarget).Mind, Is.Null,
                    "У сущности, которую отцепили, остался ум.");
                Assert.That(player.AttachedEntity, Is.EqualTo(redirect));
            });
        });

        await pair.CleanReturnAsync();
    }
}
