// What the app keeps on Android (P11 todo 2.1.5): each item's text encrypted by a key the Android Keystore makes and never gives out,
// in the app's own private preferences; nothing readable on disk.
package com.prompteleven.p11;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyPermanentlyInvalidatedException;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import android.util.Log;
import java.nio.charset.StandardCharsets;
import java.security.Key;
import java.security.KeyStore;
import javax.crypto.AEADBadTagException;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

public final class P11Keystore {
    private static final String STORE = "AndroidKeyStore";
    private static final String ALIAS = "p11";
    private static final String CIPHER = "AES/GCM/NoPadding";
    private static final int IV = 12;

    private P11Keystore() {}

    private static SharedPreferences kept(Context context) {
        return context.getSharedPreferences("p11.secure", Context.MODE_PRIVATE);
    }

    private static SecretKey key(boolean make) throws Exception {
        KeyStore store = KeyStore.getInstance(STORE);
        store.load(null);
        Key key = store.getKey(ALIAS, null);
        if (key != null || !make) return (SecretKey) key;
        KeyGenerator maker = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, STORE);
        maker.init(new KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build());
        return maker.generateKey();
    }

    /** The item's text; "" when there is none, or its key is gone for good (another phone's backup); null when it could not be read now. */
    public static synchronized String read(Context context, String item) {
        try {
            String text = kept(context).getString(item, null);
            if (text == null) return "";
            SecretKey key = key(false);
            if (key == null) return "";
            byte[] all = Base64.decode(text, Base64.NO_WRAP);
            Cipher cipher = Cipher.getInstance(CIPHER);
            cipher.init(Cipher.DECRYPT_MODE, key, new GCMParameterSpec(128, all, 0, IV));
            return new String(cipher.doFinal(all, IV, all.length - IV), StandardCharsets.UTF_8);
        } catch (AEADBadTagException | KeyPermanentlyInvalidatedException | IllegalArgumentException e) {
            Log.w("P11", "what was kept is not this phone's: " + e.getClass().getSimpleName());
            return "";
        } catch (Exception e) {
            Log.w("P11", "the kept item not read: " + e.getClass().getSimpleName());
            return null;
        }
    }

    public static synchronized boolean write(Context context, String item, String text) {
        try {
            Cipher cipher = Cipher.getInstance(CIPHER);
            cipher.init(Cipher.ENCRYPT_MODE, key(true));
            byte[] iv = cipher.getIV();
            byte[] body = cipher.doFinal(text.getBytes(StandardCharsets.UTF_8));
            byte[] all = new byte[iv.length + body.length];
            System.arraycopy(iv, 0, all, 0, iv.length);
            System.arraycopy(body, 0, all, iv.length, body.length);
            return kept(context).edit().putString(item, Base64.encodeToString(all, Base64.NO_WRAP)).commit();
        } catch (Exception e) {
            Log.w("P11", "the item not kept: " + e.getClass().getSimpleName());
            return false;
        }
    }

    public static synchronized void delete(Context context, String item) {
        kept(context).edit().remove(item).commit();
    }
}
