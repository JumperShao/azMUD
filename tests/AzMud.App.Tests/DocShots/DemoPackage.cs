using AzMud.Core.Model;

namespace AzMud.App.Tests.DocShots;

/// <summary>The settings the documentation's screenshots show: a small, realistic package a player might build.</summary>
internal static class DemoPackage
{
    public static void AddTo(Profile p)
    {
        p.Name = "Riverbend";
        var combat = p.Root.Add(new ClassFolder { Name = "Combat" });
        combat.Add(new Alias { Name = "kk", Script = "kill %1;kick %1", Comment = "Kill and kick a target" });
        combat.Add(new Alias { Name = "tt", Script = "#VAR target %1;#SAY Target: @target" });
        combat.Add(new Trigger
        {
            Pattern = "^You are hungry.$",
            Script = "eat bread",
            Comment = "Eat when hungry",
        });
        combat.Add(new Trigger
        {
            Pattern = "^(%w) attacks you!",
            Script = "#VAR target %1;kk %1",
            Comment = "Fight back",
        });
        combat.Add(new Variable { Name = "target", Value = "goblin" });

        var healing = p.Root.Add(new ClassFolder { Name = "Healing" });
        healing.Add(new Variable { Name = "hpLow", Value = "200" });
        healing.Add(new Trigger
        {
            Pattern = "^<(%d)/(%d)hp",
            Script = "#VAR hp %1;#VAR maxhp %2\n#IF (@hp < @hpLow and !@healing) {\n  #VAR healing 1\n  quaff heal\n  #ALARM +5 {#VAR healing 0}\n}",
            Comment = "Drink a potion below @hpLow",
        });

        var chat = p.Root.Add(new ClassFolder { Name = "Chat" });
        chat.Add(new Trigger
        {
            Pattern = "^(%w) tells you '(*)'",
            Script = "#CAPTURE Chat\n#BEEP",
            Comment = "Tells to the Chat window",
        });
        chat.Add(new Variable { Name = "friends", Value = "Mira|Tobin|Ash" });

        var travel = p.Root.Add(new ClassFolder { Name = "Travel" });
        travel.Add(new PathSetting { Name = "inn", Speedwalk = ".w2w" });
        travel.Add(new Alias { Name = "home", Script = "#WALK inn" });
        var onEnter = travel.Add(new EventSetting { EventName = "onRoomEnter", Script = "#IF (%roomkindname(%roomtype()) = \"shop\") {list}" });
        onEnter.Parameters.Add("$RoomKey");
        travel.Add(new Macro { Key = "F2", Script = "#WALK temple" });
        travel.Add(new Button { Caption = "Temple", Script = "#WALK temple" });
    }
}
