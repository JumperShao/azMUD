using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;

namespace AzMud.Mapper.Tests;

/// <summary>cMUD's Favorites list (<c>FavTbl</c>): Add To Favorites, folders, Rename, go to and walk.</summary>
public sealed class FavoriteTests
{
    private readonly string _file = TestMaps.Grid();
    private readonly MapDatabase _db;
    private readonly MapEditor _editor;

    public FavoriteTests()
    {
        _db = MapDatabase.Load(_file);
        _editor = new MapEditor(_db);
    }

    [Fact]
    public void Add_rename_and_remove_are_single_undo_steps()
    {
        var fav = _editor.AddFavorite(5, " The shop ");
        Assert.Equal("The shop", fav.Name);
        Assert.Equal(MapFavorite.RoomKind, fav.KindId);
        Assert.Equal(-1, fav.ParentId);
        Assert.False(fav.IsFolder);
        Assert.Same(fav, _db.FavoriteFor(5));
        Assert.Equal("Add favourite", _editor.UndoDescription);

        Assert.True(_editor.RenameFavorite(fav.Id, "Shop"));
        Assert.False(_editor.RenameFavorite(fav.Id, "Shop")); // unchanged
        Assert.Equal("Rename favourite", _editor.UndoDescription);
        Assert.True(_editor.RemoveFavorite(fav.Id));
        Assert.Null(_db.FavoriteFor(5));
        Assert.False(_editor.RemoveFavorite(fav.Id));

        _editor.Undo(); // remove
        Assert.Equal("Shop", _db.FavoriteFor(5)!.Name);
        _editor.Undo(); // rename
        Assert.Equal("The shop", _db.Favorites.Get(fav.Id)!.Name);
        _editor.Undo(); // add
        Assert.Empty(_db.Favorites);
        _editor.Redo();
        _editor.Redo();
        Assert.Equal("Shop", _db.Favorites.Get(fav.Id)!.Name);
    }

    [Fact]
    public void Folders_make_a_tree_in_order()
    {
        var shops = _editor.AddFavoriteFolder("Shops");
        Assert.True(shops.IsFolder);
        Assert.Equal(-1, shops.RoomId);
        Assert.Equal(MapFavorite.FolderKind, shops.KindId);
        var baker = _editor.AddFavorite(5, "Baker", shops.Id);
        var temple = _editor.AddFavorite(1, "Temple");
        var smith = _editor.AddFavorite(9, "Smith", shops.Id);
        var inner = _editor.AddFavoriteFolder("Inner", shops.Id);
        var orphan = _editor.AddFavorite(2, "Orphan", parentId: 999); // a missing parent is the top level
        Assert.Equal(-1, orphan.ParentId);

        Assert.Equal([("Shops", 0), ("Baker", 1), ("Smith", 1), ("Inner", 1), ("Temple", 0), ("Orphan", 0)],
            _db.FavoriteTree().Select(t => (t.Favorite.Name, t.Depth)));
        Assert.Equal([shops, temple, orphan], _db.FavoriteChildren(-1));
        Assert.Equal([baker, smith, inner], _db.FavoriteChildren(shops.Id));

        // Drag and drop: into a folder, but never into itself or below itself.
        Assert.True(_editor.MoveFavorite(temple.Id, inner.Id));
        Assert.False(_editor.MoveFavorite(shops.Id, inner.Id));
        Assert.False(_editor.MoveFavorite(shops.Id, shops.Id));
        Assert.False(_editor.MoveFavorite(shops.Id, 999));
        Assert.Equal(inner.Id, temple.ParentId);
        Assert.Equal(("Temple", 2), _db.FavoriteTree().Select(t => (t.Favorite.Name, t.Depth)).Single(t => t.Name == "Temple"));
    }

    [Fact]
    public void Removing_a_folder_moves_its_children_up_or_removes_the_branch()
    {
        var shops = _editor.AddFavoriteFolder("Shops");
        var inner = _editor.AddFavoriteFolder("Inner", shops.Id);
        var baker = _editor.AddFavorite(5, "Baker", inner.Id);
        var smith = _editor.AddFavorite(9, "Smith", shops.Id);

        Assert.True(_editor.RemoveFavorite(inner.Id));
        Assert.Equal(shops.Id, baker.ParentId); // moved up to the removed folder's parent
        Assert.Equal("Remove favourite folder", _editor.UndoDescription);
        _editor.Undo();
        Assert.Equal(inner.Id, baker.ParentId);

        Assert.True(_editor.RemoveFavorite(shops.Id, withChildren: true));
        Assert.Empty(_db.Favorites);
        _editor.Undo(); // one step restores the branch
        Assert.Equal(4, _db.Favorites.Count);
        Assert.Equal(inner.Id, _db.Favorites.Get(baker.Id)!.ParentId);
        Assert.Equal(shops.Id, _db.Favorites.Get(smith.Id)!.ParentId);
    }

    [Fact]
    public void A_parent_loop_in_the_file_does_not_hang_the_tree()
    {
        var a = _editor.AddFavoriteFolder("A");
        var b = _editor.AddFavoriteFolder("B", a.Id);
        var c = _editor.AddFavorite(3, "C", b.Id);
        a.ParentId = b.Id; // as a damaged file might have it
        var tree = _db.FavoriteTree();
        Assert.Equal(3, tree.Count);
        Assert.Contains(tree, t => t.Favorite == c);
        Assert.True(_editor.RemoveFavorite(a.Id, withChildren: true));
        Assert.Empty(_db.Favorites);
    }

    [Fact]
    public void Deleting_a_room_removes_its_favourites_and_undo_brings_them_back()
    {
        var bank = _editor.AddFavorite(5, "Bank");
        var vault = _editor.AddFavorite(6, "Vault", bank.Id); // a favourite room can hold others (Discworld.dbm)
        var again = _editor.AddFavorite(5, "Bank again");
        _editor.DeleteRoom(5);
        Assert.Empty(_db.FavoritesFor(5));
        Assert.Equal(-1, vault.ParentId);
        Assert.Single(_db.Favorites);
        _editor.Undo();
        Assert.Equal([bank.Id, again.Id], _db.FavoritesFor(5).Select(f => f.Id));
        Assert.Equal(bank.Id, vault.ParentId);
    }

    [Fact]
    public void Merging_rooms_moves_their_favourites()
    {
        var fav = _editor.AddFavorite(6, "Gate");
        _editor.MergeRooms(5, [6]);
        Assert.Equal(5, fav.RoomId);
        Assert.Same(fav, _db.FavoriteFor(5));
    }

    [Fact]
    public void Favourites_round_trip_through_the_dbm_file()
    {
        var folder = _editor.AddFavoriteFolder("Town");
        var fav = _editor.AddFavorite(5, "Shop", folder.Id);
        _db.Save();
        var reopened = MapDatabase.Load(_file);
        var loadedFolder = reopened.Favorites.Get(folder.Id)!;
        Assert.True(loadedFolder.IsFolder);
        Assert.Equal(("Town", MapFavorite.FolderKind, -1, -1), (loadedFolder.Name, loadedFolder.KindId, loadedFolder.ParentId, loadedFolder.RoomId));
        var loaded = reopened.Favorites.Get(fav.Id)!;
        Assert.Equal(("Shop", MapFavorite.RoomKind, folder.Id, 5), (loaded.Name, loaded.KindId, loaded.ParentId, loaded.RoomId));
        Assert.True(reopened.Version.GetCounter("FavID") > fav.Id);

        // Rename and remove save too; Save As copies them.
        var editor = new MapEditor(reopened);
        editor.RenameFavorite(fav.Id, "Baker");
        editor.RemoveFavorite(folder.Id);
        var copy = Path.Combine(Path.GetTempPath(), $"azmud-fav-{Guid.NewGuid():N}.dbm");
        try
        {
            reopened.SaveAs(copy);
            var third = MapDatabase.Load(copy);
            var only = Assert.Single(third.Favorites);
            Assert.Equal(("Baker", -1, 5), (only.Name, only.ParentId, only.RoomId));
        }
        finally
        {
            File.Delete(copy);
        }
    }

    [Fact]
    public void Walk_to_a_favourite_uses_the_path_finder()
    {
        var map = new MapService(_db, DirectionTable.English);
        var fav = map.Editor.AddFavorite(3, "Corner");
        var folder = map.Editor.AddFavoriteFolder("Folder");
        Assert.Null(map.FavoritePath(fav.Id)); // no current room yet
        map.SetCurrentRoom(1);
        Assert.Equal(["e", "e"], map.FavoritePath(fav.Id)!.Commands);
        Assert.Null(map.FavoritePath(folder.Id));
        Assert.Equal([1, 2, 3], map.PathToRoom(3)!.Rooms);
    }
}
