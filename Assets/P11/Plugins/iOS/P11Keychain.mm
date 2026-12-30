// One generic password in the iOS Keychain for KeychainTokenStore (ADR-0292, ADR-0298): read, written, deleted. It stays on this
// device (no backup, no iCloud) and is readable once the phone was unlocked after a restart.
#import <Foundation/Foundation.h>
#import <Security/Security.h>

static NSMutableDictionary *P11Item(const char *service, const char *account)
{
    return [@{
        (__bridge id)kSecClass : (__bridge id)kSecClassGenericPassword,
        (__bridge id)kSecAttrService : @(service),
        (__bridge id)kSecAttrAccount : @(account),
    } mutableCopy];
}

extern "C" {

/// The item's bytes, malloc'ed: p11_keychain_free them. The Keychain's status.
int p11_keychain_read(const char *service, const char *account, uint8_t **bytes, int *length)
{
    *bytes = NULL;
    *length = 0;
    NSMutableDictionary *query = P11Item(service, account);
    query[(__bridge id)kSecReturnData] = @YES;
    query[(__bridge id)kSecMatchLimit] = (__bridge id)kSecMatchLimitOne;
    CFTypeRef found = NULL;
    OSStatus status = SecItemCopyMatching((__bridge CFDictionaryRef)query, &found);
    if (status != errSecSuccess) return (int)status;
    NSData *data = CFBridgingRelease(found);
    *bytes = (uint8_t *)malloc(MAX(data.length, (NSUInteger)1));
    memcpy(*bytes, data.bytes, data.length);
    *length = (int)data.length;
    return (int)status;
}

int p11_keychain_write(const char *service, const char *account, const uint8_t *bytes, int length)
{
    NSDictionary *value = @{
        (__bridge id)kSecValueData : [NSData dataWithBytes:bytes length:(NSUInteger)length],
        (__bridge id)kSecAttrAccessible : (__bridge id)kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly,
    };
    NSMutableDictionary *item = P11Item(service, account);
    OSStatus status = SecItemUpdate((__bridge CFDictionaryRef)item, (__bridge CFDictionaryRef)value);
    if (status != errSecItemNotFound) return (int)status;
    [item addEntriesFromDictionary:value];
    return (int)SecItemAdd((__bridge CFDictionaryRef)item, NULL);
}

int p11_keychain_delete(const char *service, const char *account)
{
    return (int)SecItemDelete((__bridge CFDictionaryRef)P11Item(service, account));
}

void p11_keychain_free(uint8_t *bytes)
{
    free(bytes);
}

}
