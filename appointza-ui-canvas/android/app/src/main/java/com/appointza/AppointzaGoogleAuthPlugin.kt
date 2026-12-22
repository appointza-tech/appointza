package com.appointza

import android.content.Intent
import androidx.activity.result.ActivityResult
import com.getcapacitor.JSObject
import com.getcapacitor.Plugin
import com.getcapacitor.PluginCall
import com.getcapacitor.PluginMethod
import com.getcapacitor.annotation.ActivityCallback
import com.getcapacitor.annotation.CapacitorPlugin
import com.google.android.gms.auth.api.signin.GoogleSignIn
import com.google.android.gms.auth.api.signin.GoogleSignInAccount
import com.google.android.gms.auth.api.signin.GoogleSignInClient
import com.google.android.gms.auth.api.signin.GoogleSignInOptions
import com.google.android.gms.common.api.ApiException
import com.google.android.gms.common.api.Scope

/**
 * Native Android Google Sign-In plugin using GoogleSignInOptions with requestIdToken.
 * Avoids @codetrix-studio/capacitor-google-auth's Capacitor 8 scopes array crash and
 * secondary AccountManager/tokeninfo failures on modern Android.
 */
@CapacitorPlugin(name = "AppointzaGoogleAuth")
class AppointzaGoogleAuthPlugin : Plugin() {

    companion object {
        private const val SIGN_IN_CANCELLED = 12501
    }

    private var googleSignInClient: GoogleSignInClient? = null
    private var configuredClientId: String? = null

    private fun resolveClientId(call: PluginCall?): String {
        val fromCall = call?.getString("clientId")?.trim().orEmpty()
        if (fromCall.isNotEmpty()) return fromCall

        val googleAuthConfig = bridge?.config?.getPluginConfiguration("GoogleAuth")
        val candidates = listOf(
            googleAuthConfig?.getString("androidClientId"),
            googleAuthConfig?.getString("clientId"),
            googleAuthConfig?.getString("serverClientId"),
            context.getString(R.string.server_client_id)
        )

        return candidates.firstOrNull {
            !it.isNullOrBlank() && it != "Your Web Client Key"
        }?.trim().orEmpty()
    }

    private fun resolveScopes(call: PluginCall?): List<String> {
        val result = mutableListOf<String>()
        val callScopes = call?.getArray("scopes")
        if (callScopes != null) {
            for (i in 0 until callScopes.length()) {
                val scope = callScopes.optString(i).trim()
                if (scope.isNotEmpty()) result.add(scope)
            }
        }
        if (result.isEmpty()) {
            val configScopes = bridge?.config?.getPluginConfiguration("GoogleAuth")?.getArray("scopes")
            if (configScopes != null) {
                for (scope in configScopes) {
                    val trimmed = scope?.trim().orEmpty()
                    if (trimmed.isNotEmpty()) result.add(trimmed)
                }
            }
        }
        return result
    }

    private fun ensureClient(call: PluginCall?): GoogleSignInClient {
        val clientId = resolveClientId(call)
        if (clientId.isEmpty()) {
            throw IllegalStateException("Google Web Client ID (server_client_id) is missing.")
        }

        val existing = googleSignInClient
        if (existing != null && configuredClientId == clientId && call == null) {
            return existing
        }

        val builder = GoogleSignInOptions.Builder(GoogleSignInOptions.DEFAULT_SIGN_IN)
            .requestIdToken(clientId)
            .requestEmail()
            .requestProfile()

        val extraScopes = resolveScopes(call).filter {
            it != "openid" && it != "profile" && it != "email"
        }
        if (extraScopes.isNotEmpty()) {
            val first = Scope(extraScopes[0])
            val rest = extraScopes.drop(1).map { Scope(it) }.toTypedArray()
            builder.requestScopes(first, *rest)
        }

        val client = GoogleSignIn.getClient(context, builder.build())
        googleSignInClient = client
        configuredClientId = clientId
        return client
    }

    @PluginMethod
    fun initialize(call: PluginCall) {
        try {
            ensureClient(call)
            call.resolve()
        } catch (ex: Exception) {
            call.reject(ex.message ?: "Failed to initialize Google Sign-In", ex)
        }
    }

    @PluginMethod
    fun signIn(call: PluginCall) {
        try {
            val client = ensureClient(call)
            val signInIntent: Intent = client.signInIntent
            startActivityForResult(call, signInIntent, "handleSignInResult")
        } catch (ex: Exception) {
            call.reject(ex.message ?: "Failed to start Google Sign-In", ex)
        }
    }

    @ActivityCallback
    private fun handleSignInResult(call: PluginCall?, result: ActivityResult) {
        if (call == null) return

        val task = GoogleSignIn.getSignedInAccountFromIntent(result.data)
        try {
            val account: GoogleSignInAccount = task.getResult(ApiException::class.java)
            val idToken = account.idToken
            if (idToken.isNullOrBlank()) {
                call.reject(
                    "Google did not return an ID token. Verify server_client_id and Android OAuth SHA-1 in Firebase/Google Cloud Console.",
                    "NO_ID_TOKEN"
                )
                return
            }

            val authentication = JSObject().apply {
                put("idToken", idToken)
            }

            val payload = JSObject().apply {
                put("idToken", idToken)
                put("authentication", authentication)
                put("email", account.email ?: "")
                put("name", account.displayName ?: "")
                put("displayName", account.displayName ?: "")
                put("givenName", account.givenName ?: "")
                put("familyName", account.familyName ?: "")
                put("id", account.id ?: "")
                put("imageUrl", account.photoUrl?.toString() ?: "")
            }

            call.resolve(payload)
        } catch (e: ApiException) {
            val codeStr = e.statusCode.toString()
            if (e.statusCode == SIGN_IN_CANCELLED) {
                call.reject("Sign-in cancelled by user.", codeStr, e)
            } else {
                call.reject("Google Sign-In failed (code $codeStr): ${e.message ?: "ApiException"}", codeStr, e)
            }
        } catch (e: Exception) {
            call.reject(e.message ?: "Google Sign-In failed", e)
        }
    }

    @PluginMethod
    fun signOut(call: PluginCall) {
        try {
            val client = ensureClient(null)
            client.signOut()
                .addOnSuccessListener(activity) { call.resolve() }
                .addOnFailureListener(activity) { e -> call.reject("Sign out failed", e) }
        } catch (e: Exception) {
            call.reject("Sign out failed", e)
        }
    }
}
