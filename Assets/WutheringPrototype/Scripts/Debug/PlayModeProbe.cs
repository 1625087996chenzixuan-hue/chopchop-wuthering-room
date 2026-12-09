using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace WutheringPrototype
{
    /// <summary>
    /// Automated play-mode smoke test. Runs only when a flag file exists in
    /// Application.persistentDataPath or the editor was started with -protoProbe,
    /// so normal play sessions are untouched.
    /// </summary>
    public class PlayModeProbe : MonoBehaviour
    {
        private const string FlagName = "proto_probe.flag";

        private StringBuilder report = new StringBuilder();
        private int passed;
        private int failed;

        private void Start()
        {
            if (!ShouldRun()) return;
            StartCoroutine(RunAll());
        }

        private static bool ShouldRun()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-protoProbe", StringComparison.OrdinalIgnoreCase)) return true;
            }
            try { return File.Exists(Path.Combine(Application.persistentDataPath, FlagName)); }
            catch { return false; }
        }

        private IEnumerator RunAll()
        {
            yield return new WaitForSeconds(0.6f);
            Debug.Log("[Probe] ===== BEGIN =====");

            ExplorationPlayer player = ProtoServices.Player;
            OrbitCameraRig rig = ProtoServices.CameraRig;
            PrototypeGameState state = ProtoServices.State;
            PrototypeUI ui = ProtoServices.UI;
            InteractionService interaction = ProtoServices.Interaction;
            InspectModeController inspect = ProtoServices.Inspect;
            AIDialogueService ai = ProtoServices.AI;

            if (player == null || rig == null || state == null || ui == null)
            {
                Fail("services", "core services missing");
                Finish();
                yield break;
            }

            // Deterministic baseline for the regression checks; the Dify/Eileen sections switch modes explicitly.
            if (ai != null) ai.SetProviderMode("mock");

            // 1. movement
            player.PlaceAt(new Vector3(0.6f, 0.15f, -1.8f));
            yield return new WaitForSeconds(0.3f);
            Vector3 before = player.transform.position;
            player.useProbeInput = true;
            player.probeMove = new Vector2(0f, 1f);
            yield return new WaitForSeconds(1.0f);
            Vector3 after = player.transform.position;
            Check("move.forward", Vector3.Distance(before, after) > 0.6f,
                $"moved {Vector3.Distance(before, after):F2}m");

            // 2. collision: drive into the back wall, must stay inside the room
            player.probeMove = new Vector2(0f, 1f);
            yield return new WaitForSeconds(2.2f);
            Vector3 pos = player.transform.position;
            Check("collision.bounds", pos.z < 2.9f && pos.x > -3.9f && pos.x < 3.9f,
                $"position {pos.x:F2},{pos.z:F2}");

            player.probeMove = Vector2.zero;
            player.useProbeInput = false;
            yield return new WaitForSeconds(0.2f);

            // 3. camera orbit / zoom / reset
            rig.EnterFocus(rig.transform.position, 3f, 0f, 30f);
            rig.ExitFocus();
            float yaw0 = rig.CurrentYaw;
            rig.RotateBy(new Vector2(240f, 40f));
            yield return new WaitForSeconds(0.6f);
            Check("camera.rotate", Mathf.Abs(Mathf.DeltaAngle(yaw0, rig.CurrentYaw)) > 5f,
                $"yaw {yaw0:F1} -> {rig.CurrentYaw:F1}");

            float dist0 = rig.CurrentDistance;
            rig.ZoomBy(-0.5f);
            yield return new WaitForSeconds(0.6f);
            Check("camera.zoom", Mathf.Abs(rig.CurrentDistance - dist0) > 0.05f,
                $"distance {dist0:F2} -> {rig.CurrentDistance:F2}");

            rig.ResetView();
            yield return new WaitForSeconds(0.8f);
            Check("camera.reset", Mathf.Abs(Mathf.DeltaAngle(rig.CurrentYaw, rig.DefaultYaw)) < 3f,
                $"yaw {rig.CurrentYaw:F1} vs default {rig.DefaultYaw:F1}");

            // 4. inspect desk
            Interactable desk = FindByEntry("desk_main");
            if (desk != null)
            {
                player.PlaceAt(DeskApproachPoint(desk));
                yield return new WaitForSeconds(0.4f);

                // Baseline must be captured at the instant inspection starts (auto-rotate begins right after).
                Quaternion rotationAtEntry = desk.transform.rotation;
                interaction.TryInteract(desk);
                yield return new WaitForSeconds(0.6f);
                Check("inspect.open", inspect.IsActive, "inspect mode active");
                Check("inspect.investigated", state.IsInvestigated("desk_main"), "desk marked investigated");
                Check("inspect.clue", state.HasClue("clue_letter"), "clue_letter recorded");

                // Rotating during inspection must not persist after exiting.
                desk.transform.Rotate(Vector3.up, 63f, Space.World);
                yield return new WaitForSeconds(0.2f);
                Quaternion rotationWhileInspecting = desk.transform.rotation;
                Check("inspect.rotation.turned",
                    Quaternion.Angle(rotationAtEntry, rotationWhileInspecting) > 30f,
                    $"turned {Quaternion.Angle(rotationAtEntry, rotationWhileInspecting):F1} deg while inspecting");

                inspect.Exit();
                yield return new WaitForSeconds(0.5f);

                float residual = Quaternion.Angle(desk.transform.rotation, rotationAtEntry);
                Check("inspect.rotation.restored", residual < 1.5f,
                    $"residual {residual:F2} deg after exit");
                Check("inspect.exit", !inspect.IsActive, "inspect mode closed");
            }
            else
            {
                Fail("inspect.desk", "desk_main not found");
            }

            // 4b. AI experiment: memory must be blocked before the notebook is picked up
            {
                MemoryResourceRegistry memories = ProtoServices.Memories;
                AIActionDispatcher dispatcher = ProtoServices.Dispatcher;
                string blocker = memories != null ? memories.MissingReason("memory_desk_revisit") : "no registry";
                Check("memory.blocked.before_pickup", !string.IsNullOrEmpty(blocker), blocker);
                AIActionExecution early = dispatcher != null
                    ? dispatcher.DispatchSingle("suggest_memory", "memory_desk_revisit", "probe")
                    : new AIActionExecution { accepted = true, reason = "no dispatcher" };
                Check("ai.action.memory.rejected_early", !early.accepted, early.reason);
            }

            // 5. pickup notebook
            Interactable note = FindByEntry("desk_note");
            if (note != null)
            {
                player.PlaceAt(DeskApproachPoint(note));
                yield return new WaitForSeconds(0.4f);
                interaction.TryInteract(note);
                yield return new WaitForSeconds(0.5f);
                bool picked = ProtoServices.Inventory != null && ProtoServices.Inventory.Pickup(note);
                yield return new WaitForSeconds(0.4f);
                Check("pickup.notebook", picked && state.HasItem("item_notebook"), "notebook in inventory");
            }
            else
            {
                Fail("pickup.notebook", "desk_note not found");
            }

            // 6. journal
            ui.ShowJournal(0);
            yield return new WaitForSeconds(0.2f);
            Check("journal.open", ui.JournalOpen, "journal visible");
            Check("ui.lock.player", ProtoServices.PlayerMoveLocked, "player input locked while journal open");
            Check("ui.lock.camera", ProtoServices.CameraOrbitLocked, "camera orbit locked while journal open");
            ui.ShowJournal(1);
            yield return new WaitForSeconds(0.2f);
            Check("journal.bag", ui.JournalOpen, "bag tab visible");
            ui.HideJournal();
            yield return new WaitForSeconds(0.2f);
            Check("journal.close", !ui.JournalOpen, "journal hidden");
            Check("ui.unlock", !ProtoServices.PlayerMoveLocked, "player input restored");

            // 7. dialogue + mock AI + whitelist
            Interactable npc = FindByEntry("npc_housekeeper");
            if (npc != null && ai != null)
            {
                player.PlaceAt(new Vector3(2.1f, 0.15f, -1.6f));
                ai.OpenDialogue(npc);
                yield return new WaitForSeconds(0.3f);
                Check("dialogue.open", ai.DialogueOpen && ui.DialogueIsOpen, "dialogue panel visible");

                ai.Send("那张书桌上有什么？");
                yield return new WaitForSeconds(1.6f);
                Check("ai.mock.reply", ai.Transcript.Count > 0, $"transcript {ai.Transcript.Count} entries");
                Check("ai.talk.recorded", state.NpcTalkCount >= 1, $"npc talks {state.NpcTalkCount}");

                bool okFocus = ai.ApplyFocusResource("desk_main");
                bool badFocus = ai.ApplyFocusResource("desk_does_not_exist");
                Check("ai.whitelist.accept", okFocus, "known + investigated id accepted");
                Check("ai.whitelist.reject", !badFocus, "unknown id rejected");

                DialogueRequest ctx = ai.BuildRequest("context check");
                Check("ai.context.items", ctx.investigation.inventoryItems.Count > 0,
                    "items in AI context: " + string.Join(",", ctx.investigation.inventoryItems));
                Check("ai.context.clues", ctx.investigation.discoveredClues.Count > 0,
                    "clues in AI context: " + ctx.investigation.discoveredClues.Count);

                ai.CloseDialogue();
                yield return new WaitForSeconds(0.2f);
                Check("dialogue.close", !ai.DialogueOpen, "dialogue closed");
            }
            else
            {
                Fail("dialogue.npc", "npc_housekeeper not found");
            }

            // 8. event rule fired?
            yield return new WaitForSeconds(0.8f);
            Check("event.fired", state.FiredEvents.Count > 0, "fired: " + string.Join(",", state.FiredEvents));
            Check("event.objective", state.Objective != null && state.Objective.Contains("记忆"),
                "objective updated to '" + state.Objective + "'");

            // 8b. AI spatial action protocol
            {
                AIActionDispatcher dispatcher = ProtoServices.Dispatcher;
                MemoryResourceRegistry memories = ProtoServices.Memories;

                AIActionExecution bad = dispatcher.DispatchSingle("focus_object", "desk_does_not_exist", "probe");
                Check("ai.action.reject_unknown", !bad.accepted && bad.reason.Contains("白名单"), bad.reason);

                AIActionExecution badMemory = dispatcher.DispatchSingle("suggest_memory", "memory_hack", "probe");
                Check("ai.action.reject_bad_memory", !badMemory.accepted, badMemory.reason);

                AIActionExecution focus = dispatcher.DispatchSingle("focus_object", "desk_note", "probe");
                Check("ai.action.focus_accepted", focus.accepted, focus.result);
                Check("ai.focus.pending_offer", dispatcher.PendingFocusId == "desk_note",
                    "等待玩家点击：" + dispatcher.PendingFocusLabel);

                bool clicked = dispatcher.ExecuteFocusNow("desk_note");
                Check("ai.focus.player_click", clicked && string.IsNullOrEmpty(dispatcher.PendingFocusId),
                    "点击后镜头才转向，且入口已清除");
                Check("ai.focus.camera_entered", rig.FocusMode, "镜头进入聚焦");
                yield return new WaitForSeconds(2.4f);
                Check("ai.focus.camera_restored", !rig.FocusMode, "聚焦结束自动归还控制权");

                AIActionExecution suggest = dispatcher.DispatchSingle("suggest_memory", "memory_desk_revisit", "probe");
                Check("ai.action.memory_accepted", suggest.accepted, suggest.result);

                MemoryResourceData anchor = memories.FindForAnchor("desk_main");
                Check("memory.entry_visible", anchor != null && anchor.id == "memory_desk_revisit",
                    anchor != null ? anchor.displayName : "not available");

                bool played = memories.Play("memory_desk_revisit");
                Check("memory.played", played && state.HasViewedMemory("memory_desk_revisit") &&
                    state.HasClue("clue_memory_desk_revisit"), "viewed + clue recorded");

                yield return new WaitForSeconds(0.4f);
                Check("event.revisit_fired", state.HasFired("event_memory_revisit"),
                    "fired: " + string.Join(",", state.FiredEvents));
                Check("memory.hidden_after_view", memories.FindForAnchor("desk_main") == null,
                    "entry disappears once viewed");
            }

            // 9b. Optional: real HTTP round-trip through the local Dify proxy (mock upstream).
            if (TcpReachable("127.0.0.1", 5199))
            {
                Interactable npc2 = FindByEntry("npc_housekeeper");
                if (npc2 != null && ai != null)
                {
                    ai.OpenDialogue(npc2);
                    yield return new WaitForSeconds(0.3f);
                    ai.SetProviderMode("dify");
                    yield return new WaitForSeconds(0.3f);
                    int transcriptBefore = ai.Transcript.Count;
                    ai.Send("为什么这封信不敢署名？");

                    float waited = 0f;
                    while (ai.Transcript.Count < transcriptBefore + 2 && waited < 60f)
                    {
                        yield return new WaitForSeconds(1f);
                        waited += 1f;
                    }

                    Check("dify.http.reply", ai.Transcript.Count >= transcriptBefore + 2,
                        $"transcript={ai.Transcript.Count} waited={waited:F0}s provider={ai.ProviderName}");
                    Check("dify.conversation", !string.IsNullOrEmpty(ai.ConversationId),
                        "conversation=" + ai.ConversationId);
                    ai.SetProviderMode("mock");
                    ai.CloseDialogue();
                    yield return new WaitForSeconds(0.3f);
                }
            }
            else
            {
                Debug.Log("[Probe][SKIP] dify proxy not reachable on 127.0.0.1:5199 (mock only)");
            }

            // 8c. Scene router semantics (offline mock mirrors the proxy router)
            {
                SceneRouterClient router = ProtoServices.Router;
                if (router == null)
                {
                    Debug.LogWarning("[Probe][SKIP] scene router missing");
                }
                else
                {
                    SceneRouteResult a = router.LocalMock("信纸旁边还有什么值得看？");
                    Check("router.synonym.a", a.actions.Count > 0 && a.actions[0].target_id == "desk_note",
                        a.intent + " -> " + a.actions[0].target_id);

                    SceneRouteResult b = router.LocalMock("桌上那本东西能说明什么？");
                    Check("router.synonym.b", b.actions.Count > 0 && b.actions[0].target_id == "desk_note",
                        b.intent + " -> " + b.actions[0].target_id);

                    SceneRouteResult c = router.LocalMock("今天天气好吗？");
                    Check("router.smalltalk.none", c.actions.Count > 0 && c.actions[0].type == "none", c.intent);

                    SceneRouteResult d = router.LocalMock("这里还有别的记忆吗？");
                    Check("router.memory.offer", d.actions.Count > 0 && d.actions[0].type == "offer_memory",
                        d.intent + " -> " + d.actions[0].target_id);
                }
            }

            // 9c. Real Dify app《艾琳｜记忆房间测试 NPC》through the proxy (provider=eileen)
            if (TcpReachable("127.0.0.1", 5199))
            {
                Interactable npc3 = FindByEntry("npc_housekeeper");
                if (npc3 != null && ai != null)
                {
                    ai.OpenDialogue(npc3);
                    yield return new WaitForSeconds(0.3f);
                    ai.SetProviderMode("eileen");
                    yield return new WaitForSeconds(0.3f);

                    int beforeEileen = ai.Transcript.Count;
                    ai.Send("我现在有这本笔记了，要不要再去看看那封信？");

                    float waitedEileen = 0f;
                    while (ai.Transcript.Count < beforeEileen + 2 && waitedEileen < 60f)
                    {
                        yield return new WaitForSeconds(1f);
                        waitedEileen += 1f;
                    }

                    Check("eileen.reply", ai.Transcript.Count >= beforeEileen + 2,
                        $"transcript={ai.Transcript.Count} waited={waitedEileen:F0}s provider={ai.ProviderName}");
                    Check("eileen.intent", !string.IsNullOrEmpty(ai.LastIntent), "intent=" + ai.LastIntent);
                    AIActionExecution first = ProtoServices.Dispatcher != null && ProtoServices.Dispatcher.LastExecutions.Count > 0
                        ? ProtoServices.Dispatcher.LastExecutions[0] : null;
                    Check("eileen.action_dispatched",
                        first != null && first.accepted && first.type != "none",
                        first != null ? first.type + " -> " + first.targetId + " / " + first.result : "no dispatcher");

                    if (first != null && first.type == "focus_object")
                    {
                        Check("eileen.focus_offer_waiting",
                            ProtoServices.Dispatcher.PendingFocusId == first.targetId,
                            "等待玩家点击：" + ProtoServices.Dispatcher.PendingFocusLabel);
                        ProtoServices.Dispatcher.ClearPendingFocus();
                    }

                    ai.SetProviderMode("mock");
                    ai.CloseDialogue();
                    yield return new WaitForSeconds(0.3f);
                }
            }

            // 9. structured export
            string json = state.ExportJson();
            Check("export.json", json.Contains("\"investigatedEntries\"") && json.Contains("desk_main"),
                json.Length + " chars");
            Debug.Log("[Probe][JSON]\n" + json);

            yield return Showcase(player, ui, interaction, inspect, ai);

            Finish();
        }

        /// <summary>Puts the UI into each state for a few seconds so screenshots can be taken.</summary>
        private IEnumerator Showcase(ExplorationPlayer player, PrototypeUI ui, InteractionService interaction,
            InspectModeController inspect, AIDialogueService ai)
        {
            Interactable desk = FindByEntry("desk_main");
            if (desk != null)
            {
                player.PlaceAt(DeskApproachPoint(desk));
                yield return new WaitForSeconds(0.3f);
                interaction.TryInteract(desk);
                Debug.Log("[Probe][Showcase] inspect panel");
                yield return new WaitForSeconds(7f);
                inspect.Exit();
                yield return new WaitForSeconds(0.5f);
            }

            ui.ShowJournal(0);
            Debug.Log("[Probe][Showcase] journal");
            yield return new WaitForSeconds(7f);
            ui.HideJournal();

            Interactable npc = FindByEntry("npc_housekeeper");
            if (npc != null && ai != null)
            {
                ai.OpenDialogue(npc);
                yield return new WaitForSeconds(0.4f);
                ui.SetDialogueInputText("这间屋子里发生过什么？");
                yield return new WaitForSeconds(0.4f);
                ai.Send("这间屋子里发生过什么？");
                Debug.Log("[Probe][Showcase] dialogue");
                yield return new WaitForSeconds(9f);
                ai.CloseDialogue();
            }

            ui.ShowSubtitle("记忆片段 · 雨夜", "……那年雨很大。走廊尽头的房间一直锁着，有人把信从门缝塞进去，又从里面把门顶住。", 12f);
            Debug.Log("[Probe][Showcase] subtitle");
            yield return new WaitForSeconds(8f);
            ui.SetFocusHint("");
        }

        private static bool TcpReachable(string host, int port)
        {
            try
            {
                using (var client = new System.Net.Sockets.TcpClient())
                {
                    var task = client.ConnectAsync(host, port);
                    bool ok = task.Wait(400);
                    return ok && client.Connected;
                }
            }
            catch
            {
                return false;
            }
        }

        private static Vector3 DeskApproachPoint(Interactable target)
        {
            Vector3 p = target.transform.position;
            return new Vector3(p.x, 0.15f, p.z - 1.1f);
        }

        private static Interactable FindByEntry(string entryId)
        {
            Interactable[] all = UnityEngine.Object.FindObjectsOfType<Interactable>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].entryId == entryId) return all[i];
            }
            return null;
        }

        private void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                passed++;
                Debug.Log($"[Probe][PASS] {name} ({detail})");
            }
            else
            {
                failed++;
                Debug.LogError($"[Probe][FAIL] {name} ({detail})");
            }
        }

        private void Fail(string name, string detail)
        {
            failed++;
            Debug.LogError($"[Probe][FAIL] {name} ({detail})");
        }

        private void Finish()
        {
            Debug.Log($"[Probe] ===== END passed={passed} failed={failed} =====");
        }
    }
}
