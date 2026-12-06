using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.ClientState.Objects.Types;
using Lumina.Excel.Sheets;
using SimpleTweaksPlugin.TweakSystem;
using SimpleTweaksPlugin.Utility;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace SimpleTweaksPlugin.Tweaks;

[TweakCategory(TweakCategory.Command)]
[TweakName("Fix '/target' command")]
[TweakDescription("Allows using the default '/target' command for targeting players or NPCs by their names.")]
[Changelog("1.8.3.0", "Fixed tweak not working in french.", Author = "Aireil")]
[Changelog("1.10.12.6", "Add ability to clear target by providing no name.")]
public class FixTarget : Tweak {
    private Regex regex;
    // 只用在「沒給名字」：台服清目標前要確認是 3802「…目標名不存在。」那句，其他錯誤訊息（射程外、看不到目標…）一律放行。
    private Regex clearRegex;
    private HashSet<string> targetCommands;
    private bool loggedUnmatched;

    protected override void Enable() {
        regex = Service.ClientState.ClientLanguage switch {
            ClientLanguage.Japanese => new Regex(@"^\d+?番目のターゲット名の指定が正しくありません。： (.+)$"),
            ClientLanguage.German => new Regex(@"^Der Unterbefehl \[Name des Ziels\] an der \d+\. Stelle des Textkommandos \((.+)\) ist fehlerhaft\.$"),
            ClientLanguage.French => new Regex(@"^Le \d+er? argument “nom de la cible” est incorrect \((.*?)\)\.$"),
            ClientLanguage.English => new Regex(@"^“(.+)” is not a valid target name\.$"),
            // 台服訊息不帶名字（3802 句尾「不存在」、3803 句尾「不正確」），沒有擷取群組＝改取指令參數。
            ClientLanguage.TraditionalChinese => new Regex(@"^「.+?」出現問題：\d+號指定的目標名(?:不存在|不正確)。$"),
            _ => null
        };
        clearRegex = Service.ClientState.ClientLanguage == ClientLanguage.TraditionalChinese
            ? new Regex(@"^「.+?」出現問題：\d+號指定的目標名不存在。$")
            : null;
        targetCommands ??= LoadTargetCommands();

        Service.Chat.CheckMessageHandled += OnChatMessage;
    }

    protected override void Disable() {
        Service.Chat.CheckMessageHandled -= OnChatMessage;
    }

    private static HashSet<string> LoadTargetCommands() {
        var commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "/target", "/ziel", "/cibler" };
        try {
            // TextCommand 253＝選中（台服 /選中、/target、/ta）。
            if (Service.Data.GetExcelSheet<TextCommand>().TryGetRow(253, out var row)) {
                foreach (var name in new[] { row.Command, row.ShortCommand, row.Alias, row.ShortAlias }) {
                    var text = name.ExtractText().Trim();
                    if (text.StartsWith('/')) commands.Add(text);
                }
            }
        } catch (Exception ex) {
            SimpleLog.Error(ex, "讀不到選中指令的名稱，只認 /target");
        }

        return commands;
    }

    private unsafe void OnChatMessage(XivChatType type, int timestamp, ref SeString sender, ref SeString message, ref bool isHandled) {
        if (type != XivChatType.ErrorMessage) return;
        if (Common.LastCommand == null || Common.LastCommand->StringPtr.Value == null) return;
        var lastCommandStr = Common.LastCommand->ToString();
        var space = lastCommandStr.IndexOf(' ');
        var commandWord = space < 0 ? lastCommandStr : lastCommandStr[..space];
        if (targetCommands == null || !targetCommands.Contains(commandWord)) return;
        var text = message.TextValue;
        var argument = CommandArgument(lastCommandStr);

        if (string.IsNullOrWhiteSpace(argument)) {
            if (clearRegex != null && !clearRegex.IsMatch(text)) {
                LogUnmatched(commandWord, false, text, argument);
                return;
            }

            Service.Targets.Target = null;
            Service.Targets.SoftTarget = null;
            isHandled = true;
            return;
        }

        if (regex == null) return;
        var match = regex.Match(text);
        if (!match.Success) {
            LogUnmatched(commandWord, true, text, argument);
            return;
        }

        var searchName = (match.Groups[1].Success ? match.Groups[1].Value : argument).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(searchName)) return;

        IGameObject closestMatch = null;
        var closestDistance = float.MaxValue;
        var player = Service.Objects.LocalPlayer;
        if (player == null) return;
        foreach (var actor in Service.Objects) {
            if (actor == null) continue;
            if (!actor.Name.TextValue.Contains(searchName, System.StringComparison.InvariantCultureIgnoreCase) || !((GameObjectStruct*)actor.Address)->GetIsTargetable()) continue;
            var distance = Vector3.Distance(player.Position, actor.Position);
            if (closestMatch == null) {
                closestMatch = actor;
                closestDistance = distance;
                continue;
            }

            if (!(closestDistance > distance)) continue;
            closestMatch = actor;
            closestDistance = distance;
        }

        if (closestMatch == null) return;
        isHandled = true;
        
        Service.Targets.Target = closestMatch;
    }

    // 只印一次：用來判斷台服「/選中 名字」實際印 3802 還是 3803、以及 LastCommand 存的是不是使用者打的字面；不寫指令參數。
    private void LogUnmatched(string commandWord, bool hasArgument, string text, string argument) {
        if (loggedUnmatched) return;
        if (!text.Contains("出現問題") && !text.Contains(commandWord, StringComparison.OrdinalIgnoreCase)) return;
        loggedUnmatched = true;
        if (argument.Length > 0) text = text.Replace(argument, "<參數>", StringComparison.OrdinalIgnoreCase);
        SimpleLog.Information($"[FixTarget] 選中指令後的錯誤訊息沒對上樣板（指令「{commandWord}」、{(hasArgument ? "有" : "沒有")}參數）：{text}");
    }

    private static string CommandArgument(string command) {
        var space = command.IndexOf(' ');
        if (space < 0) return string.Empty;
        return command[(space + 1)..].Trim().Trim('"', '“', '”', '「', '」').Trim();
    }
}
