using AzMud.Mapper.Model;

namespace AzMud.Mapper.Storage;

/// <summary>
/// The cMUD 3 map schema: table DDL exactly as written by cMUD 3.34 (taken from a 3.34-created map), the seed rows of a
/// new map, and the column mapping of each table onto the model classes.
/// </summary>
internal static class CmudSchema
{
    /// <summary>CREATE TABLE statements, in the order cMUD 3.34 creates them.</summary>
    public static readonly IReadOnlyDictionary<string, string> TableDdl = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["IconTbl"] = "CREATE TABLE IconTbl ([IconId] INTEGER PRIMARY KEY,[Bitmap] BLOB,[Filename] VARCHAR(255),[UID1] INTEGER DEFAULT 0,[UID2] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
        ["ZoneTbl"] = "CREATE TABLE ZoneTbl ([ZoneId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[ZoneFile] VARCHAR(80),[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP,[Script] TEXT,[Desc] TEXT,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[MinX] INTEGER DEFAULT 0,[MinY] INTEGER DEFAULT 0,[MinZ] INTEGER DEFAULT 0,[MaxX] INTEGER DEFAULT 0,[MaxY] INTEGER DEFAULT 0,[MaxZ] INTEGER DEFAULT 0,[Background] VARCHAR(80),[XScale] INTEGER DEFAULT 0,[YScale] INTEGER DEFAULT 0,[XOffset] INTEGER DEFAULT 0,[YOffset] INTEGER DEFAULT 0,[Divisor] INTEGER DEFAULT 1,[Multiplier] INTEGER DEFAULT 1,[DefSize] INTEGER DEFAULT 0,[DefSizeY] INTEGER DEFAULT 0,[Res] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[GridXInc] INTEGER DEFAULT 120,[GridYInc] INTEGER DEFAULT 120,[GridXOff] INTEGER DEFAULT 0,[GridYOff] INTEGER DEFAULT 0,[GridCol] INTEGER DEFAULT 0,[Flags] INTEGER DEFAULT 0,[Parent] INTEGER DEFAULT -1)",
        ["MetaTbl"] = "CREATE TABLE MetaTbl ([MetaId] INTEGER PRIMARY KEY,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Label] VARCHAR(255),[DrawData] BLOB,[HasData] BOOLEAN DEFAULT False,[Ref] INTEGER DEFAULT 0,[UID1] INTEGER DEFAULT 0,[UID2] INTEGER DEFAULT 0,[IconID] INTEGER DEFAULT -1,[ZoneID] INTEGER DEFAULT -1,[Color] INTEGER DEFAULT 536870911,[Flags] INTEGER DEFAULT 0,[ParentID] INTEGER DEFAULT -1,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
        ["KindTbl"] = "CREATE TABLE KindTbl ([KindId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[Desc] VARCHAR(255),[IconID] INTEGER DEFAULT -1,[Color] INTEGER DEFAULT 536870911,[MetaID] INTEGER DEFAULT -1,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Ref] INTEGER DEFAULT 0,[Flags] INTEGER DEFAULT 0,[Script] TEXT,[UserID] INTEGER DEFAULT 0,[StyleID] INTEGER DEFAULT 0,[ParentID] INTEGER DEFAULT -1,[DrawDef] BOOLEAN DEFAULT True,[Pen] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
        ["ObjectTbl"] = "CREATE TABLE ObjectTbl ([ObjId] INTEGER PRIMARY KEY,[Name] VARCHAR(255),[IDName] VARCHAR(255),[Hint] VARCHAR(255),[Desc] TEXT,[KindID] INTEGER DEFAULT 0,[IconID] INTEGER DEFAULT -1,[RefNum] INTEGER DEFAULT 0,[fKey] INTEGER DEFAULT 0,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[ExitX] INTEGER DEFAULT 0,[ExitY] INTEGER DEFAULT 0,[ExitZ] INTEGER DEFAULT 0,[Cost] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[MetaID] INTEGER DEFAULT -1,[StyleID] INTEGER DEFAULT 0,[LabelDir] INTEGER DEFAULT 11,[Enabled] BOOLEAN DEFAULT True,[Script] TEXT,[Param] VARCHAR(80),[UserStr] VARCHAR(255),[UserInt] INTEGER DEFAULT 0,[Content] TEXT,[Flags] INTEGER DEFAULT 0,[Deleted] BOOLEAN DEFAULT False,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP,[DateAdded] TIMESTAMP,[ServerID] INTEGER DEFAULT -1,[ZoneID] INTEGER DEFAULT 1)",
        ["ExitKindTbl"] = "CREATE TABLE ExitKindTbl ([ExitKindId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[Desc] VARCHAR(255),[Script] TEXT,[Style] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[InnerWidth] INTEGER DEFAULT 0,[InnerColor] INTEGER DEFAULT 536870911,[FillColor] INTEGER DEFAULT 536870911,[DoorColor] INTEGER DEFAULT 536870911,[Flags] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[MetaID] INTEGER DEFAULT -1,[IconID] INTEGER DEFAULT -1,[UserID] INTEGER DEFAULT 0,[ParentID] INTEGER DEFAULT -1,[DrawDef] BOOLEAN DEFAULT True,[Modified] TIMESTAMP)",
        ["NoteTbl"] = "CREATE TABLE NoteTbl ([NoteId] INTEGER PRIMARY KEY,[ObjID] INTEGER DEFAULT -1,[Note] TEXT,[Category] INTEGER DEFAULT 0,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Deleted] BOOLEAN DEFAULT False,[Modified] TIMESTAMP)",
        ["StyleTbl"] = "CREATE TABLE StyleTbl ([StyleId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[ParentID] INTEGER DEFAULT -1,[FontName] VARCHAR(80),[FontSize] INTEGER DEFAULT 10,[FontStyle] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[Color2] INTEGER DEFAULT 536870911,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
        ["ExitTbl"] = "CREATE TABLE ExitTbl ([ExitId] INTEGER PRIMARY KEY,[ExitIdTo] INTEGER DEFAULT -1,[FromID] INTEGER DEFAULT -1,[ToID] INTEGER DEFAULT -1,[ExitKindID] INTEGER DEFAULT 0,[Name] VARCHAR(80),[Param] VARCHAR(80),[Label] VARCHAR(80),[X0] INTEGER DEFAULT 0,[Y0] INTEGER DEFAULT 0,[Z0] INTEGER DEFAULT 0,[X1] INTEGER DEFAULT 0,[Y1] INTEGER DEFAULT 0,[Z1] INTEGER DEFAULT 0,[Distance] INTEGER DEFAULT 0,[Script] TEXT,[Color] INTEGER DEFAULT 536870911,[MetaID] INTEGER DEFAULT -1,[DrawRev] BOOLEAN DEFAULT False,[DirType] INTEGER DEFAULT 0,[DirToType] INTEGER DEFAULT 0,[Tested] BOOLEAN DEFAULT True,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
        ["FavTbl"] = "CREATE TABLE FavTbl ([FavId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[KindID] INTEGER DEFAULT -1,[ParentID] INTEGER DEFAULT -1,[ObjID] INTEGER DEFAULT -1)",
        ["DrawTbl"] = "CREATE TABLE DrawTbl ([DrawId] INTEGER PRIMARY KEY,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Name] VARCHAR(255),[Hint] VARCHAR(255),[MetaID] INTEGER DEFAULT -1,[StyleID] INTEGER DEFAULT 0,[ZoneID] INTEGER DEFAULT -1,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
        ["VersTbl"] = "CREATE TABLE VersTbl ([VersId] INTEGER PRIMARY KEY,[VersNum] INTEGER DEFAULT 0,[IconID] INTEGER DEFAULT 1,[MetaID] INTEGER DEFAULT 1,[DrawID] INTEGER DEFAULT 1,[KindID] INTEGER DEFAULT 1,[FavID] INTEGER DEFAULT 1,[ZoneID] INTEGER DEFAULT 1,[ObjID] INTEGER DEFAULT 1,[ExitKindID] INTEGER DEFAULT 1,[NoteID] INTEGER DEFAULT 1,[StyleID] INTEGER DEFAULT 1,[ExitID] INTEGER DEFAULT 1,[PortalID] INTEGER DEFAULT 1,[DirID] INTEGER DEFAULT 1)",
        ["DirTbl"] = "CREATE TABLE DirTbl ([DirId] INTEGER PRIMARY KEY,[DirName] VARCHAR(80),[DirRef] INTEGER DEFAULT 0,[RevId] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Dz] INTEGER DEFAULT 0)",
        ["PortalTbl"] = "CREATE TABLE PortalTbl ([PortalId] INTEGER PRIMARY KEY,[ToID] INTEGER DEFAULT 0,[Cost] INTEGER DEFAULT 0,[ZoneID] INTEGER DEFAULT -1,[Name] VARCHAR(255),[Flags] INTEGER DEFAULT 0,[Enable] BOOLEAN DEFAULT True,[Modified] TIMESTAMP)",
    };

    /// <summary>Indexes created by cMUD 3.34 (names as written by that build, including its odd <c>DrawZone ON ZoneTbl</c>).</summary>
    public static readonly IReadOnlyList<string> IndexDdl =
    [
        "CREATE INDEX OName ON ObjectTbl ([Name])",
        "CREATE INDEX OID ON ObjectTbl ([IDName])",
        "CREATE INDEX OX ON ObjectTbl ([X])",
        "CREATE INDEX OY ON ObjectTbl ([Y])",
        "CREATE INDEX OZ ON ObjectTbl ([Z])",
        "CREATE INDEX ZName ON ZoneTbl ([Name])",
        "CREATE INDEX MZone ON MetaTbl ([ZoneID])",
        "CREATE INDEX MU1 ON MetaTbl ([UID1])",
        "CREATE INDEX MU2 ON MetaTbl ([UID2])",
        "CREATE INDEX IMeta ON ExitTbl ([MetaID])",
        "CREATE INDEX FName ON FavTbl ([Name])",
        "CREATE INDEX DrawM ON DrawTbl ([MetaID])",
        "CREATE INDEX KParent ON KindTbl ([ParentID])",
        "CREATE INDEX EKParent ON ExitKindTbl ([ParentID])",
        "CREATE INDEX ZParent ON ZoneTbl ([Parent])",
        "CREATE INDEX FParent ON FavTbl ([ParentID])",
        "CREATE INDEX ObjZoneID ON ObjectTbl ([ZoneID])",
        "CREATE INDEX ObjKindID ON ObjectTbl ([KindID])",
        "CREATE INDEX ExitFrom ON ExitTbl ([FromID])",
        "CREATE INDEX ExitTo ON ExitTbl ([ToID])",
        "CREATE INDEX ExitKind ON ExitTbl ([ExitKindID])",
        "CREATE INDEX FavObjID ON FavTbl ([ObjID])",
        "CREATE INDEX NoteObjID ON NoteTbl ([ObjID])",
        "CREATE INDEX DObj ON ObjectTbl ([Deleted])",
        "CREATE INDEX NoteCat ON NoteTbl ([Category])",
        "CREATE INDEX ObjRef ON ObjectTbl ([RefNum])",
        "CREATE INDEX DrawZone ON ZoneTbl ([ZoneID])",
        "CREATE INDEX KindFlag ON KindTbl ([Flags])",
        "CREATE INDEX ObjfKey ON ObjectTbl ([fKey])",
        "CREATE INDEX DirExit ON ExitTbl ([DirType])",
        "CREATE INDEX DirToExit ON ExitTbl ([DirToType])",
        "CREATE INDEX ExitToExit ON ExitTbl ([ExitIDTo])",
        "CREATE INDEX DrawZ ON DrawTbl ([ZoneID])",
        "CREATE INDEX PortalN ON PortalTbl ([Name])",
    ];

    public static readonly TableSchema<MapRoom> Rooms = new("ObjectTbl", "ObjId", () => new MapRoom(), db => db.Rooms,
        (r, t) => r.Modified = t,
        Col.Id<MapRoom>("ObjId"),
        Col.Text<MapRoom>("Name", r => r.Name, (r, v) => r.Name = v),
        Col.Text<MapRoom>("IDName", r => r.ShortName, (r, v) => r.ShortName = v),
        Col.Text<MapRoom>("Hint", r => r.Hint, (r, v) => r.Hint = v),
        Col.Text<MapRoom>("Desc", r => r.Description, (r, v) => r.Description = v),
        Col.Int<MapRoom>("KindID", r => r.KindId, (r, v) => r.KindId = v),
        Col.Int<MapRoom>("IconID", r => r.IconId, (r, v) => r.IconId = v, -1),
        Col.Int<MapRoom>("RefNum", r => r.Vnum, (r, v) => r.Vnum = v),
        Col.Int<MapRoom>("fKey", r => r.FKey, (r, v) => r.FKey = v),
        Col.Int<MapRoom>("X", r => r.X, (r, v) => r.X = v),
        Col.Int<MapRoom>("Y", r => r.Y, (r, v) => r.Y = v),
        Col.Int<MapRoom>("Z", r => r.Z, (r, v) => r.Z = v),
        Col.Int<MapRoom>("Dx", r => r.Width, (r, v) => r.Width = v),
        Col.Int<MapRoom>("Dy", r => r.Height, (r, v) => r.Height = v),
        Col.Int<MapRoom>("ExitX", r => r.ExitX, (r, v) => r.ExitX = v),
        Col.Int<MapRoom>("ExitY", r => r.ExitY, (r, v) => r.ExitY = v),
        Col.Int<MapRoom>("ExitZ", r => r.ExitZ, (r, v) => r.ExitZ = v),
        Col.Int<MapRoom>("Cost", r => r.Cost, (r, v) => r.Cost = v),
        Col.Color<MapRoom>("Color", r => r.Color, (r, v) => r.Color = v),
        Col.Int<MapRoom>("MetaID", r => r.MetaId, (r, v) => r.MetaId = v, -1),
        Col.Int<MapRoom>("StyleID", r => r.StyleId, (r, v) => r.StyleId = v),
        Col.Int<MapRoom>("LabelDir", r => r.LabelDirRaw, (r, v) => r.LabelDirRaw = v, 11),
        Col.Bool<MapRoom>("Enabled", r => r.Enabled, (r, v) => r.Enabled = v, true),
        Col.Text<MapRoom>("Script", r => r.Script, (r, v) => r.Script = v),
        Col.Text<MapRoom>("Param", r => r.Param, (r, v) => r.Param = v),
        Col.Text<MapRoom>("UserStr", r => r.UserString, (r, v) => r.UserString = v),
        Col.Int<MapRoom>("UserInt", r => r.UserInt, (r, v) => r.UserInt = v),
        Col.Text<MapRoom>("Content", r => r.Content, (r, v) => r.Content = v),
        Col.Int<MapRoom>("Flags", r => (int)r.Flags, (r, v) => r.Flags = (RoomFlags)v),
        Col.Bool<MapRoom>("Deleted", r => r.IsDeleted, (r, v) => r.IsDeleted = v, false),
        Col.Int<MapRoom>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Time<MapRoom>("Modified", r => r.Modified, (r, v) => r.Modified = v),
        Col.Time<MapRoom>("DateAdded", r => r.DateAdded, (r, v) => r.DateAdded = v),
        Col.Int<MapRoom>("ServerID", r => r.ServerId, (r, v) => r.ServerId = v, -1),
        Col.Int<MapRoom>("ZoneID", r => r.ZoneId, (r, v) => r.ZoneId = v, 1));

    public static readonly TableSchema<MapExit> Exits = new("ExitTbl", "ExitId", () => new MapExit(), db => db.Exits,
        (r, t) => r.Modified = t,
        Col.Id<MapExit>("ExitId"),
        Col.Int<MapExit>("ExitIdTo", r => r.ReverseId, (r, v) => r.ReverseId = v, -1),
        Col.Int<MapExit>("FromID", r => r.FromId, (r, v) => r.FromId = v, -1),
        Col.Int<MapExit>("ToID", r => r.ToId, (r, v) => r.ToId = v, -1),
        Col.Int<MapExit>("ExitKindID", r => r.KindId, (r, v) => r.KindId = v),
        Col.Text<MapExit>("Name", r => r.Command, (r, v) => r.Command = v),
        Col.Text<MapExit>("Param", r => r.DoorName, (r, v) => r.DoorName = v),
        Col.Text<MapExit>("Label", r => r.Label, (r, v) => r.Label = v),
        Col.Int<MapExit>("X0", r => r.X0, (r, v) => r.X0 = v),
        Col.Int<MapExit>("Y0", r => r.Y0, (r, v) => r.Y0 = v),
        Col.Int<MapExit>("Z0", r => r.Z0, (r, v) => r.Z0 = v),
        Col.Int<MapExit>("X1", r => r.X1, (r, v) => r.X1 = v),
        Col.Int<MapExit>("Y1", r => r.Y1, (r, v) => r.Y1 = v),
        Col.Int<MapExit>("Z1", r => r.Z1, (r, v) => r.Z1 = v),
        Col.Int<MapExit>("Distance", r => r.Distance, (r, v) => r.Distance = v),
        Col.Text<MapExit>("Script", r => r.Script, (r, v) => r.Script = v),
        Col.Color<MapExit>("Color", r => r.Color, (r, v) => r.Color = v),
        Col.Int<MapExit>("MetaID", r => r.MetaId, (r, v) => r.MetaId = v, -1),
        Col.Bool<MapExit>("DrawRev", r => r.DrawReverse, (r, v) => r.DrawReverse = v, false),
        Col.Int<MapExit>("DirType", r => r.DirTypeRaw, (r, v) => r.DirTypeRaw = v),
        Col.Int<MapExit>("DirToType", r => r.DirToTypeRaw, (r, v) => r.DirToTypeRaw = v),
        Col.Bool<MapExit>("Tested", r => r.Tested, (r, v) => r.Tested = v, true),
        Col.Int<MapExit>("Flags", r => (int)r.Flags, (r, v) => r.Flags = (ExitFlags)v),
        Col.Int<MapExit>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Time<MapExit>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapZone> Zones = new("ZoneTbl", "ZoneId", () => new MapZone(), db => db.Zones,
        (r, t) => r.Modified = t,
        Col.Id<MapZone>("ZoneId"),
        Col.Text<MapZone>("Name", r => r.Name, (r, v) => r.Name = v),
        Col.Text<MapZone>("ZoneFile", r => r.ZoneFile, (r, v) => r.ZoneFile = v),
        Col.Int<MapZone>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Time<MapZone>("Modified", r => r.Modified, (r, v) => r.Modified = v),
        Col.Text<MapZone>("Script", r => r.Script, (r, v) => r.Script = v),
        Col.Text<MapZone>("Desc", r => r.Description, (r, v) => r.Description = v),
        Col.Int<MapZone>("X", r => r.X, (r, v) => r.X = v),
        Col.Int<MapZone>("Y", r => r.Y, (r, v) => r.Y = v),
        Col.Int<MapZone>("Z", r => r.Z, (r, v) => r.Z = v),
        Col.Int<MapZone>("Dx", r => r.Dx, (r, v) => r.Dx = v),
        Col.Int<MapZone>("Dy", r => r.Dy, (r, v) => r.Dy = v),
        Col.Int<MapZone>("MinX", r => r.MinX, (r, v) => r.MinX = v),
        Col.Int<MapZone>("MinY", r => r.MinY, (r, v) => r.MinY = v),
        Col.Int<MapZone>("MinZ", r => r.MinZ, (r, v) => r.MinZ = v),
        Col.Int<MapZone>("MaxX", r => r.MaxX, (r, v) => r.MaxX = v),
        Col.Int<MapZone>("MaxY", r => r.MaxY, (r, v) => r.MaxY = v),
        Col.Int<MapZone>("MaxZ", r => r.MaxZ, (r, v) => r.MaxZ = v),
        Col.Text<MapZone>("Background", r => r.Background, (r, v) => r.Background = v),
        Col.Int<MapZone>("XScale", r => r.XScale, (r, v) => r.XScale = v),
        Col.Int<MapZone>("YScale", r => r.YScale, (r, v) => r.YScale = v),
        Col.Int<MapZone>("XOffset", r => r.XOffset, (r, v) => r.XOffset = v),
        Col.Int<MapZone>("YOffset", r => r.YOffset, (r, v) => r.YOffset = v),
        Col.Int<MapZone>("Divisor", r => r.Divisor, (r, v) => r.Divisor = v, 1),
        Col.Int<MapZone>("Multiplier", r => r.Multiplier, (r, v) => r.Multiplier = v, 1),
        Col.Int<MapZone>("DefSize", r => r.DefSize, (r, v) => r.DefSize = v),
        Col.Int<MapZone>("DefSizeY", r => r.DefSizeY, (r, v) => r.DefSizeY = v),
        Col.Int<MapZone>("Res", r => r.Res, (r, v) => r.Res = v),
        Col.Color<MapZone>("Color", r => r.Color, (r, v) => r.Color = v),
        Col.Int<MapZone>("GridXInc", r => r.GridXInc, (r, v) => r.GridXInc = v, 120),
        Col.Int<MapZone>("GridYInc", r => r.GridYInc, (r, v) => r.GridYInc = v, 120),
        Col.Int<MapZone>("GridXOff", r => r.GridXOff, (r, v) => r.GridXOff = v),
        Col.Int<MapZone>("GridYOff", r => r.GridYOff, (r, v) => r.GridYOff = v),
        Col.Int<MapZone>("GridCol", r => r.GridColor.Value, (r, v) => r.GridColor = new CmudColor(v)),
        Col.Int<MapZone>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Int<MapZone>("Parent", r => r.ParentId, (r, v) => r.ParentId = v, -1));

    public static readonly TableSchema<MapRoomKind> RoomKinds = new("KindTbl", "KindId", () => new MapRoomKind(), db => db.RoomKinds,
        (r, t) => r.Modified = t,
        Col.Id<MapRoomKind>("KindId"),
        Col.Text<MapRoomKind>("Name", r => r.Name, (r, v) => r.Name = v),
        Col.Text<MapRoomKind>("Desc", r => r.Description, (r, v) => r.Description = v),
        Col.Int<MapRoomKind>("IconID", r => r.IconId, (r, v) => r.IconId = v, -1),
        Col.Color<MapRoomKind>("Color", r => r.Color, (r, v) => r.Color = v),
        Col.Int<MapRoomKind>("MetaID", r => r.MetaId, (r, v) => r.MetaId = v, -1),
        Col.Int<MapRoomKind>("Dx", r => r.Dx, (r, v) => r.Dx = v),
        Col.Int<MapRoomKind>("Dy", r => r.Dy, (r, v) => r.Dy = v),
        Col.Int<MapRoomKind>("Ref", r => r.Ref, (r, v) => r.Ref = v),
        Col.Int<MapRoomKind>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Text<MapRoomKind>("Script", r => r.Script, (r, v) => r.Script = v),
        Col.Int<MapRoomKind>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Int<MapRoomKind>("StyleID", r => r.StyleId, (r, v) => r.StyleId = v),
        Col.Int<MapRoomKind>("ParentID", r => r.ParentId, (r, v) => r.ParentId = v, -1),
        Col.Bool<MapRoomKind>("DrawDef", r => r.DrawDefault, (r, v) => r.DrawDefault = v, true),
        Col.Int<MapRoomKind>("Pen", r => r.Pen, (r, v) => r.Pen = v),
        Col.Time<MapRoomKind>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapExitKind> ExitKinds = new("ExitKindTbl", "ExitKindId", () => new MapExitKind(), db => db.ExitKinds,
        (r, t) => r.Modified = t,
        Col.Id<MapExitKind>("ExitKindId"),
        Col.Text<MapExitKind>("Name", r => r.Name, (r, v) => r.Name = v),
        Col.Text<MapExitKind>("Desc", r => r.Description, (r, v) => r.Description = v),
        Col.Text<MapExitKind>("Script", r => r.Script, (r, v) => r.Script = v),
        Col.Int<MapExitKind>("Style", r => r.Style, (r, v) => r.Style = v),
        Col.Color<MapExitKind>("Color", r => r.Color, (r, v) => r.Color = v),
        Col.Int<MapExitKind>("InnerWidth", r => r.InnerWidth, (r, v) => r.InnerWidth = v),
        Col.Color<MapExitKind>("InnerColor", r => r.InnerColor, (r, v) => r.InnerColor = v),
        Col.Color<MapExitKind>("FillColor", r => r.FillColor, (r, v) => r.FillColor = v),
        Col.Color<MapExitKind>("DoorColor", r => r.DoorColor, (r, v) => r.DoorColor = v),
        Col.Int<MapExitKind>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Int<MapExitKind>("Dx", r => r.Dx, (r, v) => r.Dx = v),
        Col.Int<MapExitKind>("MetaID", r => r.MetaId, (r, v) => r.MetaId = v, -1),
        Col.Int<MapExitKind>("IconID", r => r.IconId, (r, v) => r.IconId = v, -1),
        Col.Int<MapExitKind>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Int<MapExitKind>("ParentID", r => r.ParentId, (r, v) => r.ParentId = v, -1),
        Col.Bool<MapExitKind>("DrawDef", r => r.DrawDefault, (r, v) => r.DrawDefault = v, true),
        Col.Time<MapExitKind>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapLabel> Labels = new("DrawTbl", "DrawId", () => new MapLabel(), db => db.Labels,
        (r, t) => r.Modified = t,
        Col.Id<MapLabel>("DrawId"),
        Col.Int<MapLabel>("X", r => r.X, (r, v) => r.X = v),
        Col.Int<MapLabel>("Y", r => r.Y, (r, v) => r.Y = v),
        Col.Int<MapLabel>("Z", r => r.Z, (r, v) => r.Z = v),
        Col.Int<MapLabel>("Dx", r => r.Width, (r, v) => r.Width = v),
        Col.Int<MapLabel>("Dy", r => r.Height, (r, v) => r.Height = v),
        Col.Text<MapLabel>("Name", r => r.Text, (r, v) => r.Text = v),
        Col.Text<MapLabel>("Hint", r => r.Hint, (r, v) => r.Hint = v),
        Col.Int<MapLabel>("MetaID", r => r.MetaId, (r, v) => r.MetaId = v, -1),
        Col.Int<MapLabel>("StyleID", r => r.StyleId, (r, v) => r.StyleId = v),
        Col.Int<MapLabel>("ZoneID", r => r.ZoneId, (r, v) => r.ZoneId = v, -1),
        Col.Int<MapLabel>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Int<MapLabel>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Time<MapLabel>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapMeta> Metas = new("MetaTbl", "MetaId", () => new MapMeta(), db => db.Metas,
        (r, t) => r.Modified = t,
        Col.Id<MapMeta>("MetaId"),
        Col.Int<MapMeta>("X", r => r.X, (r, v) => r.X = v),
        Col.Int<MapMeta>("Y", r => r.Y, (r, v) => r.Y = v),
        Col.Int<MapMeta>("Z", r => r.Z, (r, v) => r.Z = v),
        Col.Int<MapMeta>("Dx", r => r.Dx, (r, v) => r.Dx = v),
        Col.Int<MapMeta>("Dy", r => r.Dy, (r, v) => r.Dy = v),
        Col.Text<MapMeta>("Label", r => r.Label, (r, v) => r.Label = v),
        Col.Blob<MapMeta>("DrawData", r => r.DrawData, (r, v) => r.DrawData = v),
        Col.Bool<MapMeta>("HasData", r => r.HasData, (r, v) => r.HasData = v, false),
        Col.Int<MapMeta>("Ref", r => r.Ref, (r, v) => r.Ref = v),
        Col.Int<MapMeta>("UID1", r => r.Uid1, (r, v) => r.Uid1 = v),
        Col.Int<MapMeta>("UID2", r => r.Uid2, (r, v) => r.Uid2 = v),
        Col.Int<MapMeta>("IconID", r => r.IconId, (r, v) => r.IconId = v, -1),
        Col.Int<MapMeta>("ZoneID", r => r.ZoneId, (r, v) => r.ZoneId = v, -1),
        Col.Color<MapMeta>("Color", r => r.Color, (r, v) => r.Color = v),
        Col.Int<MapMeta>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Int<MapMeta>("ParentID", r => r.ParentId, (r, v) => r.ParentId = v, -1),
        Col.Int<MapMeta>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Time<MapMeta>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapNote> Notes = new("NoteTbl", "NoteId", () => new MapNote(), db => db.Notes,
        (r, t) => r.Modified = t,
        Col.Id<MapNote>("NoteId"),
        Col.Int<MapNote>("ObjID", r => r.RoomId, (r, v) => r.RoomId = v, -1),
        Col.Text<MapNote>("Note", r => r.Text, (r, v) => r.Text = v),
        Col.Int<MapNote>("Category", r => r.Category, (r, v) => r.Category = v),
        Col.Int<MapNote>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Int<MapNote>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Bool<MapNote>("Deleted", r => r.IsDeleted, (r, v) => r.IsDeleted = v, false),
        Col.Time<MapNote>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapPortal> Portals = new("PortalTbl", "PortalId", () => new MapPortal(), db => db.Portals,
        (r, t) => r.Modified = t,
        Col.Id<MapPortal>("PortalId"),
        Col.Int<MapPortal>("ToID", r => r.ToId, (r, v) => r.ToId = v),
        Col.Int<MapPortal>("Cost", r => r.Cost, (r, v) => r.Cost = v),
        Col.Int<MapPortal>("ZoneID", r => r.ZoneId, (r, v) => r.ZoneId = v, -1),
        Col.Text<MapPortal>("Name", r => r.Command, (r, v) => r.Command = v),
        Col.Int<MapPortal>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Bool<MapPortal>("Enable", r => r.Enabled, (r, v) => r.Enabled = v, true),
        Col.Time<MapPortal>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapStyle> Styles = new("StyleTbl", "StyleId", () => new MapStyle(), db => db.Styles,
        (r, t) => r.Modified = t,
        Col.Id<MapStyle>("StyleId"),
        Col.Text<MapStyle>("Name", r => r.Name, (r, v) => r.Name = v),
        Col.Int<MapStyle>("ParentID", r => r.ParentId, (r, v) => r.ParentId = v, -1),
        Col.Text<MapStyle>("FontName", r => r.FontName, (r, v) => r.FontName = v),
        Col.Int<MapStyle>("FontSize", r => r.FontSize, (r, v) => r.FontSize = v, 10),
        Col.Int<MapStyle>("FontStyle", r => r.FontStyle, (r, v) => r.FontStyle = v),
        Col.Color<MapStyle>("Color", r => r.Color, (r, v) => r.Color = v),
        Col.Color<MapStyle>("Color2", r => r.Color2, (r, v) => r.Color2 = v),
        Col.Int<MapStyle>("Flags", r => r.Flags, (r, v) => r.Flags = v),
        Col.Int<MapStyle>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Time<MapStyle>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapIcon> Icons = new("IconTbl", "IconId", () => new MapIcon(), db => db.Icons,
        (r, t) => r.Modified = t,
        Col.Id<MapIcon>("IconId"),
        Col.Blob<MapIcon>("Bitmap", r => r.Bitmap, (r, v) => r.Bitmap = v),
        Col.Text<MapIcon>("Filename", r => r.Filename, (r, v) => r.Filename = v),
        Col.Int<MapIcon>("UID1", r => r.Uid1, (r, v) => r.Uid1 = v),
        Col.Int<MapIcon>("UID2", r => r.Uid2, (r, v) => r.Uid2 = v),
        Col.Int<MapIcon>("UserID", r => r.UserId, (r, v) => r.UserId = v),
        Col.Time<MapIcon>("Modified", r => r.Modified, (r, v) => r.Modified = v));

    public static readonly TableSchema<MapFavorite> Favorites = new("FavTbl", "FavId", () => new MapFavorite(), db => db.Favorites,
        null,
        Col.Id<MapFavorite>("FavId"),
        Col.Text<MapFavorite>("Name", r => r.Name, (r, v) => r.Name = v),
        Col.Int<MapFavorite>("KindID", r => r.KindId, (r, v) => r.KindId = v, -1),
        Col.Int<MapFavorite>("ParentID", r => r.ParentId, (r, v) => r.ParentId = v, -1),
        Col.Int<MapFavorite>("ObjID", r => r.RoomId, (r, v) => r.RoomId = v, -1));

    public static readonly TableSchema<MapDirectionRow> Directions = new("DirTbl", "DirId", () => new MapDirectionRow(), db => db.DirectionRows,
        null,
        Col.Id<MapDirectionRow>("DirId"),
        Col.Text<MapDirectionRow>("DirName", r => r.Name, (r, v) => r.Name = v),
        Col.Int<MapDirectionRow>("DirRef", r => r.SpeedwalkCode, (r, v) => r.SpeedwalkCode = v),
        Col.Int<MapDirectionRow>("RevId", r => r.ReverseId, (r, v) => r.ReverseId = v),
        Col.Int<MapDirectionRow>("Dx", r => r.Dx, (r, v) => r.Dx = v),
        Col.Int<MapDirectionRow>("Dy", r => r.Dy, (r, v) => r.Dy = v),
        Col.Int<MapDirectionRow>("Dz", r => r.Dz, (r, v) => r.Dz = v));

    /// <summary>VersTbl counter columns in schema order.</summary>
    public static readonly IReadOnlyList<string> VersionCounterColumns =
        ["IconID", "MetaID", "DrawID", "KindID", "FavID", "ZoneID", "ObjID", "ExitKindID", "NoteID", "StyleID", "ExitID", "PortalID", "DirID"];

    /// <summary>Seeds a new, empty map with the rows cMUD creates: DirTbl, ExitKindTbl, KindTbl, StyleTbl, VersTbl.</summary>
    public static void Seed(MapDatabase db)
    {
        (string Name, char Ref, int Rev, int Dx, int Dy, int Dz)[] dirs =
        [
            ("north", 'n', 5, 0, -200, 0), ("ne", 'j', 6, 200, -200, 0), ("east", 'e', 7, 200, 0, 0), ("se", 'l', 8, 200, 200, 0),
            ("south", 's', 1, 0, 200, 0), ("sw", 'k', 2, -200, 200, 0), ("west", 'w', 3, -200, 0, 0), ("nw", 'h', 4, -200, -200, 0),
            ("up", 'u', 10, 0, 0, 100), ("down", 'd', 9, 0, 0, -100),
        ];
        for (var i = 0; i < dirs.Length; i++)
        {
            var d = dirs[i];
            db.DirectionRows.Insert(new MapDirectionRow
            {
                Id = i + 1, Name = d.Name, SpeedwalkCode = d.Ref, ReverseId = d.Rev, Dx = d.Dx, Dy = d.Dy, Dz = d.Dz,
            });
        }
        db.ExitKinds.Insert(new MapExitKind { Id = 0, Name = "Normal Exit" });
        db.ExitKinds.Insert(new MapExitKind
        {
            Id = 1, Name = "Door", Script = "open %1", FillColor = new CmudColor(16777215), Flags = MapExitKind.DoorFlag,
        });
        db.ExitKinds.Insert(new MapExitKind
        {
            Id = 2, Name = "Locked Door", Script = "unlock %1;open %1", FillColor = new CmudColor(0),
            Flags = MapExitKind.DoorFlag | MapExitKind.LockedFlag,
        });
        db.RoomKinds.Insert(new MapRoomKind { Id = 0, Name = "Room" });
        db.Styles.Insert(new MapStyle { Id = 0, Name = "Default", FontName = "Arial", FontSize = 10 });
        db.Version.Id = 1;
        db.Version.SchemaVersion = MapVersionInfo.CurrentSchemaVersion;
        foreach (var c in VersionCounterColumns) db.Version.LoadCounter(c, 1);
        db.Version.LoadCounter("ExitKindID", 3);
        db.Version.LoadCounter("DirID", 11);
    }
}
