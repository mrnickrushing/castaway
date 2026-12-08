// iCloud key-value storage for the Last Tide save (CloudSave.cs). The save is a few kilobytes, well inside the
// store's 1 MB; iOS uploads it in the background and brings it down on the player's other devices.
#import <Foundation/Foundation.h>

static char *LTCopy(NSString *s)
{
    if (s == nil) return NULL;
    const char *u = [s UTF8String];
    char *out = (char *)malloc(strlen(u) + 1);
    strcpy(out, u);
    return out; // the C# marshaller frees it
}

// Counts iCloud's "changed externally" notices: the first sync after install or on a new device, and saves from the
// player's other devices. CloudSave polls the count; a new island writes nothing until the first sync has come in.
static volatile int gLTChanges = 0;
static id gLTObserver = nil;

static void LTObserve()
{
    if (gLTObserver != nil) return;
    NSUbiquitousKeyValueStore *kv = [NSUbiquitousKeyValueStore defaultStore];
    gLTObserver = [[NSNotificationCenter defaultCenter] addObserverForName:NSUbiquitousKeyValueStoreDidChangeExternallyNotification
        object:kv queue:nil usingBlock:^(NSNotification *note) { __sync_fetch_and_add(&gLTChanges, 1); }];
    [kv synchronize];
}

extern "C"
{
    // Signed in to iCloud on this device (the store works only then).
    bool LTCloudAvailable()
    {
        LTObserve();
        return [[NSFileManager defaultManager] ubiquityIdentityToken] != nil;
    }

    // How many external changes have arrived since launch.
    int LTCloudChanges()
    {
        LTObserve();
        return gLTChanges;
    }

    void LTCloudSet(const char *key, const char *value)
    {
        NSUbiquitousKeyValueStore *kv = [NSUbiquitousKeyValueStore defaultStore];
        [kv setString:[NSString stringWithUTF8String:value] forKey:[NSString stringWithUTF8String:key]];
        [kv synchronize];
    }

    char *LTCloudGet(const char *key)
    {
        NSUbiquitousKeyValueStore *kv = [NSUbiquitousKeyValueStore defaultStore];
        return LTCopy([kv stringForKey:[NSString stringWithUTF8String:key]]);
    }

    void LTCloudRemove(const char *key)
    {
        NSUbiquitousKeyValueStore *kv = [NSUbiquitousKeyValueStore defaultStore];
        [kv removeObjectForKey:[NSString stringWithUTF8String:key]];
        [kv synchronize];
    }

    // Pulls what iCloud has now (call at launch, before reading).
    void LTCloudSync()
    {
        [[NSUbiquitousKeyValueStore defaultStore] synchronize];
    }
}
