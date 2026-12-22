// Test-only volatile SDK factory. Never compiled into the production macro.
using System;
using System.Reflection;
using SwissAcademic.Citavi;
using SwissAcademic.Citavi.Settings;

public static class TestSdkIsolation {
    public static int WebStoreRequests;
    public static Project CreateProject(){
        var engine=CitaviEngine.CreateVolatileEngine();
        var store=new InMemorySettingsStore(IdentityType.Windows);
        var provider=new CitaviSettingsProvider(store,SettingsFetchType.Lazy);
        // Deny real web-store creation before any setting can be read.
        var factory=typeof(CitaviSettingsProvider).GetField("<WebStoreFactory>k__BackingField",BindingFlags.Instance|BindingFlags.NonPublic);
        var field=typeof(CitaviEngine).GetField("_settings",BindingFlags.Instance|BindingFlags.NonPublic);
        if(factory==null||field==null)throw new Exception("SDK settings isolation hooks unavailable; no entity tests allowed.");
        if(field.GetValue(engine)!=null)throw new Exception("SDK volatile factory unexpectedly preloaded settings; stop before entity creation.");
        factory.SetValue(provider,new Func<TableStorageSettingsStore>(delegate{WebStoreRequests++;return null;}));
        var settings=new CitaviEngineSettings(engine,null,provider);
        field.SetValue(engine,settings);
        settings.General.UserName="CitaviBridgeSynthetic";
        if(!Object.ReferenceEquals(provider.LocalStore,store)||!Object.ReferenceEquals(engine.Settings,settings)||settings.General.UserName!="CitaviBridgeSynthetic")
            throw new Exception("Volatile in-memory settings isolation not confirmed.");
        return new Project(engine);
    }
}
