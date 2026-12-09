using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

[InitializeOnLoad]
public static class TradeIntegrationValidation
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath,"../../.utmp/TradeIntegrationQA"));
    static string Save => Path.Combine(Root,"preview-inventory.json");
    static IEnumerator steps;
    static double deadline;
    static int lastFrame=-1;
    static PlayerInventory inv;
    static HideoutDialogue dialogue;
    static HideoutNpc npc;
    static TopDownPlayer player;
    static int failures;
    static TradeIntegrationValidation() { EditorApplication.update += Tick; }
    public static void Start()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run via Unity -batchmode -executeMethod TradeIntegrationValidation.Start");
        Directory.CreateDirectory(Root);
        foreach (var path in new[] { Save, Save+".bak", Save+".tmp", Path.ChangeExtension(Save,".npc.json"), Path.ChangeExtension(Save,".npc.json")+".bak", Path.ChangeExtension(Save,".npc.json")+".tmp" })
            File.Delete(path); // Only this harness's fixed, isolated fixture files.
        File.WriteAllText(Path.Combine(Root,"results.txt"),"Merged main integration / Unity "+Application.unityVersion+" / actual Hideout Play Mode\n");
        NpcProgressValidation.Run(); Log("PASS existing NPC persistence regression suite");
        InventorySaveValidation.ValidateFiles(); Log("PASS existing inventory persistence regression suite");
        SessionState.SetString("InventorySave.TestPath",Save);
        SessionState.SetBool("TradeIntegrationQA.Run",true);
        EditorSceneManager.OpenScene("Assets/Scenes/Hideout_Bunker.unity");
        EditorApplication.isPlaying=true;
    }
    public static void VerifyRestart()
    {
        var state=new InventorySaveStore(Save).Load(ItemCatalog.Load());
        bool same=state!=null && InventorySaveStore.Capture(state)==File.ReadAllText(Path.Combine(Root,"expected.json"));
        File.AppendAllText(Path.Combine(Root,"results.txt"),(same?"PASS":"FAIL")+" independent Unity process exact saved-state restoration\n");
        SessionState.SetString("InventorySave.TestPath",Save);
        bool npcRestored=HideoutProgression.GetProgress("qa-npc","write.retry")==2;
        File.AppendAllText(Path.Combine(Root,"results.txt"),(npcRestored?"PASS":"FAIL")+" independent process NPC retry persistence\n");
        EditorApplication.Exit(same && npcRestored?0:3);
    }
    static void Log(string text) { File.AppendAllText(Path.Combine(Root,"results.txt"),text+"\n"); Debug.Log("TradeIntegrationQA "+text); }
    static void Check(bool ok,string text) { Log((ok?"PASS ":"FAIL ")+text); if(!ok) failures++; }
    static void Need(bool ok,string text) { if(!ok) throw new Exception(text); }
    static void Click(string name) { var b=GameObject.Find(name)?.GetComponent<Button>(); Need(b && b.interactable,"Missing/disabled UI button "+name); b.onClick.Invoke(); }
    static string Snapshot()=>InventorySaveStore.Capture(inv.State);
    static string Disk()=>File.ReadAllText(Save);
    static FileStream LockSave()=>new FileStream(Save+".tmp",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    static void Tick()
    {
        if(!SessionState.GetBool("TradeIntegrationQA.Run",false) || !EditorApplication.isPlaying) return;
        if(deadline==0) deadline=EditorApplication.timeSinceStartup+180;
        EditorApplication.QueuePlayerLoopUpdate();
        if(Time.frameCount==lastFrame) return;
        lastFrame=Time.frameCount;
        try
        {
            if(EditorApplication.timeSinceStartup>deadline) throw new Exception("Play-mode test timeout");
            if(steps==null)
            {
                inv=UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
                if(!inv || !inv.GetComponent<InventoryView>() || !GameplayLocalization.Ready) return;
                steps=Run();
            }
            if(!steps.MoveNext()) Finish();
        }
        catch(Exception ex) { Log("HARNESS ERROR "+ex); failures++; Finish(); }
    }
    static void Finish()
    {
        SessionState.SetBool("TradeIntegrationQA.Run",false);
        Log("FINISHED findings="+failures);
        if(inv) { inv.Close(); inv.SaveNow(); File.WriteAllText(Path.Combine(Root,"expected.json"),Snapshot()); }
        EditorApplication.Exit(failures==0?0:2);
    }
    static IEnumerator Run()
    {
        Check(PlayerInventory.SavePath==Save,"isolated test save path");
        player=inv.GetComponent<TopDownPlayer>(); dialogue=inv.GetComponent<HideoutDialogue>();
        npc=UnityEngine.Object.FindObjectsByType<HideoutNpc>(FindObjectsSortMode.None).First(n=>n.hasShop && QuestView.HasQuests(n));
        player.enabled=false;
        var controller=player.GetComponent<CharacterController>(); controller.enabled=false;
        player.transform.position=npc.interactionPoint.position+npc.transform.forward*.15f;
        Physics.SyncTransforms();
        Need(npc.CanTalk(player),"Cannot interact with authored NPC at interaction point");
        inv.Bag.Clear(); inv.State.AddMoney(10000); Need(inv.SaveNow(),"Initial save");
        Check(dialogue.Open(npc),"open authored NPC dialogue "+npc.npcId);
        Click("OpenShop"); Check(inv.IsShopOpen,"dialogue trade button opens shop");
        yield return null;
        var item=npc.shopItems.First(i=>i && i.buyPrice>0 && i.StackLimit>=3);
        var row=GameObject.Find("ShopItem_"+Array.IndexOf(npc.shopItems,item));
        Need(row,"Shop row"); row.transform.Find("BuyButton").GetComponent<Button>().onClick.Invoke();
        Check(inv.GetComponent<InventoryView>().IsTradeQuantityOpen,"purchase button opens quantity UI");
        Click("Plus"); Click("Plus");
        int money=inv.State.Money, stock=ShopStockState.Available(npc,item), count=inv.Bag.Count(item);
        Click("Confirm");
        Check(inv.State.Money==money-3*item.buyPrice && inv.Bag.Count(item)==count+3 && ShopStockState.Available(npc,item)==stock-3,"UI buy 3 updates money, bag, stock exactly");
        Check(InventorySaveStore.Capture(new InventorySaveStore(Save).Load(ItemCatalog.Load()))==Snapshot(),"purchase persisted exactly");
        yield return null;
        var stack=inv.Bag.Stacks.First(s=>s.item==item);
        Need(stack.quantity>=3,"Bought stack keeps at least 3 items");
        money=inv.State.Money; count=inv.Bag.Count(item); int unitPrice=inv.SellPrice(item);
        Click("SellTab");
        Check(inv.SellTabOpen && inv.ContainerInventory==inv.SellBox,"sell tab shows the sell box");
        Check(inv.MoveSlot(inv.Bag,stack.Slot,inv.SellBox,0,2)==2,"two items move into the sell box");
        Click("SellBoxButton");
        Check(inv.State.Money==money+2*unitPrice && inv.Bag.Count(item)==count-2 && inv.SellBox.Stacks.Count==0,"UI sell 2 updates money and quantity exactly");
        Click("BuyTab");
        Check(InventorySaveStore.Capture(new InventorySaveStore(Save).Load(ItemCatalog.Load()))==Snapshot(),"sale persisted exactly");
        string before=Snapshot(), msg;
        Check(!inv.TryBuyItem(item,int.MaxValue,out msg) && Snapshot()==before,"oversized purchase rejected without mutation");
        Check(!inv.TrySellItem(InventoryArea.Bag,stack.Slot,int.MaxValue,out msg) && Snapshot()==before,"oversized sale rejected without mutation");
        inv.SaveNow(); before=Snapshot(); string disk=Disk(); stock=ShopStockState.Available(npc,item);
        int bagEvents=0, moneyEvents=0;
        Action bagListener=()=>bagEvents++; Action<int> moneyListener=_=>moneyEvents++;
        inv.Bag.Changed+=bagListener; inv.State.MoneyChanged+=moneyListener;
        using(LockSave())
        {
            bool result=inv.TryBuyItem(item,1,out msg);
            Check(!result && Snapshot()==before && ShopStockState.Available(npc,item)==stock,"purchase write failure returns failure and rolls back all state");
            Log("OBSERVED buy failure: returned="+result+" message="+msg+" memoryChanged="+(before!=Snapshot())+" diskUnchanged="+(disk==Disk()));
        }
        inv.SaveNow(); before=Snapshot(); disk=Disk();
        stack=inv.Bag.Stacks.First(s=>s.item==item);
        using(LockSave())
        {
            bool result=inv.TrySellItem(InventoryArea.Bag,stack.Slot,1,out msg);
            Check(!result && Snapshot()==before,"sale write failure returns failure and rolls back all state");
            Log("OBSERVED sale failure: returned="+result+" message="+msg+" memoryChanged="+(before!=Snapshot())+" diskUnchanged="+(disk==Disk()));
        }
        Check(bagEvents==0 && moneyEvents==0,"failed trades publish no bag or money change events");
        inv.Bag.Changed-=bagListener; inv.State.MoneyChanged-=moneyListener;
        // Loaded weapons must retain their physical stack, slot and magazine on rollback.
        var gun=ItemCatalog.Load().Find("weapon_revolver");
        inv.Bag.Add(gun,1); var physical=inv.Bag.Stacks.First(s=>s.item==gun);
        int gunSlot=physical.Slot; var magazine=physical.GetWeaponState(inv.Pockets,2);
        bool acceptAll=npc.buyAllItems; npc.buyAllItems=true;
        Need(inv.SaveNow(),"Weapon failure fixture save"); before=Snapshot(); disk=Disk();
        using(LockSave())
            Check(!inv.TrySellItem(InventoryArea.Bag,gunSlot,1,out msg) && Snapshot()==before && Disk()==disk &&
                ReferenceEquals(inv.Bag.At(gunSlot),physical) && ReferenceEquals(physical.GetWeaponState(inv.Pockets),magazine) && magazine.Loaded==2,
                "failed whole-weapon sale preserves stack identity, slot, magazine and disk");
        npc.buyAllItems=acceptAll;
        Check(inv.SaveNow(),"save succeeds again after injected file lock released");
        // Combined autosave may fail, but an inventory-only transaction must still commit.
        Need(HideoutProgression.SetProgress("qa-npc","write.retry",1),"NPC fixture save");
        using(new FileStream(HideoutProgression.SavePath+".tmp",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            Check(!HideoutProgression.SetProgress("qa-npc","write.retry",2) && !inv.SaveNow(),"NPC-only write failure is real and combined autosave reports failure");
            Check(inv.TryBuyItem(item,1,out msg),"purchase commits independently of NPC-only write failure");
            stack=inv.Bag.Stacks.First(s=>s.item==item);
            Check(inv.TrySellItem(InventoryArea.Bag,stack.Slot,1,out msg),"sale commits independently of NPC-only write failure");
        }
        inv.Close(); yield return null;
        Check(dialogue.Open(npc),"reopen NPC dialogue for quests"); Click("OpenQuests");
        Check(dialogue.IsQuestOpen,"quest button opens authored quest UI");
        var quest=npc.quests.First(q=>q && q.IsValid);
        inv.SaveNow(); before=Snapshot(); disk=Disk();
        using(LockSave())
        {
            bool result=dialogue.TryAcceptQuest(quest,out msg);
            Check(!result && Snapshot()==before && disk==Disk(),"quest acceptance write failure rolls back and preserves disk");
            Log("OBSERVED acceptance failure message="+msg);
        }
        yield return null;
        using(new FileStream(HideoutProgression.SavePath+".tmp",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            HideoutProgression.SetProgress("qa-npc","write.retry",10);
            Check(!HideoutProgression.SaveNow(),"NPC write remains blocked during quest acceptance");
            Click("AcceptQuest");
        }
        Check(dialogue.GetQuestStatus(quest)==QuestStatus.Active,"UI accepts quest");
        Check(new InventorySaveStore(Save).Load(ItemCatalog.Load()).Quests.GetStatus(quest.questId)==QuestStatus.Active,"accepted quest persisted");
        inv.Bag.Clear();
        Check(!dialogue.TrySubmitQuest(quest,out msg),"quest submission rejects missing required items");
        foreach(var required in quest.requiredItems) inv.Bag.Add(required.item,required.quantity+1);
        Need(inv.SaveNow(),"Pre-submit save"); before=Snapshot(); disk=Disk();
        using(LockSave())
        {
            bool result=dialogue.TrySubmitQuest(quest,out msg);
            Check(!result && Snapshot()==before && disk==Disk(),"quest submission write failure restores items, money, active status and disk");
            Log("OBSERVED submission failure message="+msg);
        }
        yield return null;
        money=inv.State.Money;
        using(new FileStream(HideoutProgression.SavePath+".tmp",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            // Force a fresh NPC payload so the no-op-save optimization cannot bypass the lock.
            HideoutProgression.SetProgress("qa-npc","write.retry",11);
            Check(!HideoutProgression.SaveNow(),"NPC write is blocked during quest completion");
            Click("AcceptQuest");
        }
        Check(dialogue.GetQuestStatus(quest)==QuestStatus.Completed && inv.State.Money==money+quest.rewardMoney && quest.requiredItems.All(r=>inv.Bag.Count(r.item)==1),"UI submits exact required quantities and grants reward once");
        Check(InventorySaveStore.Capture(new InventorySaveStore(Save).Load(ItemCatalog.Load()))==Snapshot(),"completed quest and reward persisted together");
        before=Snapshot(); Check(!dialogue.TrySubmitQuest(quest,out msg) && before==Snapshot(),"duplicate reward blocked");
        dialogue.Close();
        yield return null;
        Need(HideoutProgression.SetProgress("qa-npc","write.retry",2),"NPC retry after unlocking");
        Check(inv.SaveNow(),"combined autosave recovers after NPC file unlock");
        var legacy=JsonUtility.FromJson<InventorySaveStore.SaveData>(Snapshot()); legacy.version=1;
        var migrated=InventorySaveStore.Decode(JsonUtility.ToJson(legacy),ItemCatalog.Load());
        Check(migrated.Money==1000 && migrated.Quests.GetStatus(quest.questId)==QuestStatus.NotAccepted && migrated.Bag.Count(quest.requiredItems[0].item)==1,"v1 save migration retains inventory and initializes money/quests");
        // Verify both sides of the UI merge, including disable while a quantity dialog is open.
        Need(inv.OpenShop(npc),"Reopen shop for UI lifecycle check"); yield return null;
        var view=inv.GetComponent<InventoryView>();
        row=GameObject.Find("ShopItem_"+Array.IndexOf(npc.shopItems,item));
        row.transform.Find("BuyButton").GetComponent<Button>().onClick.Invoke();
        inv.Close(); Check(!view.IsTradeQuantityOpen && !GameObject.Find("ItemDetails"),"inventory close clears quantity dialog and item details");
        yield return null;
        Need(inv.OpenShop(npc),"Reopen shop after close"); yield return null;
        row=GameObject.Find("ShopItem_"+Array.IndexOf(npc.shopItems,item));
        row.transform.Find("BuyButton").GetComponent<Button>().onClick.Invoke();
        view.enabled=false; Check(!view.IsTradeQuantityOpen && !view.IsContextMenuOpen && !GameObject.Find("ItemDetails"),"UI disable clears trade and inspection state");
        view.enabled=true; inv.Close(); yield return null;
        Directory.CreateDirectory(Path.GetFullPath("../.utmp/WeaponIcons"));
        InventoryContextValidation.Run(); Log("PASS existing context-menu regression suite");
        inv.Close(); yield return null;
        InventoryLifecycleValidation.Run(); Log("PASS existing container/portrait lifecycle regression suite");
        Log("NORMAL FLOW + WRITE FAILURE CHECKS COMPLETE");
    }
}
