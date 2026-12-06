using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using SimpleTweaksPlugin.Enums;
using SimpleTweaksPlugin.TweakSystem;
using SimpleTweaksPlugin.Utility;

namespace SimpleTweaksPlugin.Tweaks.Tooltips; 

[TweakName("Track Faded Orchestrion Rolls")]
[TweakDescription("Adds the collectable checkmark to Faded Orchestrion Rolls.")]
[TweakAuthor("KazWolfe")]
[Changelog("1.8.7.0", "Fixed tweak not functioning at all.")]
[Changelog("1.9.3.0", "Added tracking for faded rolls with multiple crafts.", Author = "KazWolfe")]
public unsafe class TrackFadedRolls : TooltipTweaks.SubTweak {
    // Thank you to ascclemens for the inspiration to do this through GoodMemory, as well as the base model for how to
    // get the crafted orchestrion rolls from the faded ones.
    
    [TweakHook(typeof(UIState), nameof(UIState.IsItemActionUnlocked), nameof(IsItemActionUnlockedDetour))]
    private HookWrapper<UIState.Delegates.IsItemActionUnlocked> isItemActionUnlockedHookWrapper;

    [LinkHandler(LinkHandlerId.TrackFadedRollsIdentifier)]
    private DalamudLinkPayload identifier;
    
    private readonly Dictionary<uint, List<Item>> craftedRollsCache = new();
    private bool loggedRowLookupFailure;

    // 別的插件（例：InventoryTools 登入時整批查解鎖狀態）也會呼叫這個函式：只有被查的就是滑過的那張樂譜才改答案。
    private long IsItemActionUnlockedDetour(UIState* uiState, void* item) {
        if (item == null || !IsHoveredItemOrchestrion(out var luminaItem) || !IsSameItemRow(item, luminaItem.RowId)) {
           return isItemActionUnlockedHookWrapper!.Original(uiState, item);
        }

        var areAllUnlocked = GetRollsCraftedWithItem(luminaItem)
            .TrueForAll(o => UIState.Instance()->PlayerState.IsOrchestrionRollUnlocked(o.AdditionalData.RowId));

        return areAllUnlocked ? 1 : 2;
    }
    
    public override void OnGenerateItemTooltip(NumberArrayData* numberArrayData, StringArrayData* stringArrayData) {
        if (!IsHoveredItemOrchestrion(out var luminaItem)) return;

        var craftResults = GetRollsCraftedWithItem(luminaItem);
        if (craftResults.Count > 1) {
            var description = GetTooltipString(stringArrayData, TooltipTweaks.ItemTooltipField.ItemDescription);
            
            if (description.Payloads.Any(payload => payload is DalamudLinkPayload dlp && dlp.CommandId == identifier.CommandId)) return; // Don't append when it already exists.

            description.Payloads.Add(identifier);
            description.Payloads.Add(RawPayload.LinkTerminator);
            
            description.Payloads.Add(new NewLinePayload());
            description.Payloads.Add(new TextPayload(Loc.T("Craftable Orchestrion Rolls")));
            
            foreach (var craftedRoll in craftResults) {
                var isRollUnlocked = UIState.Instance()->PlayerState.IsOrchestrionRollUnlocked(craftedRoll.AdditionalData.RowId);
                
                description.Payloads.Add(new NewLinePayload());
                description.Payloads.Add(new UIForegroundPayload((ushort)(isRollUnlocked ? 45 : 14)));
                description.Payloads.Add(new TextPayload(Loc.T("    {0} (Acquired: {1})", craftedRoll.Name, isRollUnlocked ? Loc.T("Yes") : Loc.T("No"))));
                description.Payloads.Add(new UIForegroundPayload(0));
            }
            
            try {
                SetTooltipString(stringArrayData, TooltipTweaks.ActionTooltipField.Description, description);
            } catch (Exception ex) {
                SimpleLog.Error(ex);
            }
        }
    }
    
    private bool IsSameItemRow(void* item, uint itemId) {
        try {
            return item == TooltipTweaks.GetItemRowUntracked(itemId);
        } catch (Exception ex) {
            if (!loggedRowLookupFailure) {
                loggedRowLookupFailure = true;
                SimpleLog.Error(ex, "TrackFadedRolls: GetItemRowById failed, roll tracking disabled");
            }
            return false;
        }
    }

    private List<Item> GetRollsCraftedWithItem(Item item) {
        if (craftedRollsCache.TryGetValue(item.RowId, out var cached)) return cached;
        var result = Service.Data.Excel.GetSheet<Recipe>()!
            .Where(r => r.Ingredient.Any(i => i.IsValid && i.Value.RowId == item.RowId))
            .Where(r => r.ItemResult.IsValid)
            .Select(r => r.ItemResult.Value)
            .ToList()!;
        craftedRollsCache[item.RowId] = result;
        return result;
    }

    private static bool IsHoveredItemOrchestrion(out Item item) => Service.Data.GetExcelSheet<Item>().TryGetRow(Item.ItemId, out item) && item is { FilterGroup: 12, ItemUICategory.RowId: 94, LevelItem.RowId: 1 };
}
