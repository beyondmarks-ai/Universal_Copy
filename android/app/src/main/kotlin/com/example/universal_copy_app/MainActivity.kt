package com.example.universal_copy_app

import android.content.Intent
import android.net.Uri
import android.os.Bundle
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel
import java.io.File

class MainActivity : FlutterActivity() {
    private val channelName = "universal_copy/incoming"
    private var pendingPayload: Map<String, Any?>? = null
    private var methodChannel: MethodChannel? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        pendingPayload = payloadFromIntent(intent)
    }

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)

        methodChannel = MethodChannel(flutterEngine.dartExecutor.binaryMessenger, channelName)
        methodChannel?.setMethodCallHandler { call, result ->
            when (call.method) {
                "takeInitialPayload" -> {
                    result.success(pendingPayload)
                    pendingPayload = null
                }
                else -> result.notImplemented()
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        pendingPayload = payloadFromIntent(intent)
        methodChannel?.invokeMethod("incomingPayload", pendingPayload)
    }

    private fun payloadFromIntent(intent: Intent?): Map<String, Any?>? {
        if (intent == null) {
            return null
        }

        return when (intent.action) {
            Intent.ACTION_PROCESS_TEXT -> {
                val text = intent.getCharSequenceExtra(Intent.EXTRA_PROCESS_TEXT)?.toString()
                if (text.isNullOrBlank()) null else mapOf("text" to text)
            }
            Intent.ACTION_SEND -> payloadFromSendIntent(intent)
            Intent.ACTION_SEND_MULTIPLE -> payloadFromSendMultipleIntent(intent)
            else -> null
        }
    }

    private fun payloadFromSendIntent(intent: Intent): Map<String, Any?>? {
        val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString()
        if (!text.isNullOrBlank()) {
            return mapOf("text" to text)
        }

        val stream = intent.getParcelableExtra<Uri>(Intent.EXTRA_STREAM) ?: return null
        val localPath = copyUriToCache(stream)
        return if (localPath == null) null else mapOf("filePaths" to listOf(localPath))
    }

    private fun payloadFromSendMultipleIntent(intent: Intent): Map<String, Any?>? {
        val streams = intent.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM) ?: return null
        val localPaths = streams.mapNotNull { copyUriToCache(it) }
        return if (localPaths.isEmpty()) null else mapOf("filePaths" to localPaths)
    }

    private fun copyUriToCache(uri: Uri): String? {
        return try {
            val fileName = queryFileName(uri) ?: "shared-${System.currentTimeMillis()}"
            val target = uniqueCacheFile(fileName)

            contentResolver.openInputStream(uri)?.use { input ->
                target.outputStream().use { output ->
                    input.copyTo(output)
                }
            } ?: return null

            target.absolutePath
        } catch (_: Exception) {
            null
        }
    }

    private fun queryFileName(uri: Uri): String? {
        if (uri.scheme == "file") {
            return uri.lastPathSegment
        }

        val projection = arrayOf(android.provider.OpenableColumns.DISPLAY_NAME)
        contentResolver.query(uri, projection, null, null, null)?.use { cursor ->
            val index = cursor.getColumnIndex(android.provider.OpenableColumns.DISPLAY_NAME)
            if (index >= 0 && cursor.moveToFirst()) {
                return cursor.getString(index)
            }
        }

        return uri.lastPathSegment
    }

    private fun uniqueCacheFile(fileName: String): File {
        val folder = File(cacheDir, "incoming")
        folder.mkdirs()

        val safeName = fileName.replace(Regex("[\\\\/:*?\"<>|]"), "_")
        var target = File(folder, safeName)
        var index = 1

        while (target.exists()) {
            val extensionIndex = safeName.lastIndexOf('.')
            val base = if (extensionIndex > 0) safeName.substring(0, extensionIndex) else safeName
            val extension = if (extensionIndex > 0) safeName.substring(extensionIndex) else ""
            target = File(folder, "$base-$index$extension")
            index++
        }

        return target
    }
}
