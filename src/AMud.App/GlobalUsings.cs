// AMud.Core.Model.EventHandler (the #EVENT setting) collides with System.EventHandler wherever
// AMud.Core.Model is imported; make the delegate win and give the setting an unambiguous alias.
global using EventHandler = System.EventHandler;
global using EventSetting = AMud.Core.Model.EventHandler;
