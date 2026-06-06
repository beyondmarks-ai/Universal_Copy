package com.example.universal_copy_app

import android.content.Context
import androidx.work.CoroutineWorker
import androidx.work.WorkerParameters
import com.google.firebase.FirebaseApp
import com.google.firebase.Timestamp
import com.google.firebase.firestore.FirebaseFirestore
import kotlinx.coroutines.tasks.await
import java.util.UUID

class UniversalCopyTextWorker(
    appContext: Context,
    workerParams: WorkerParameters,
) : CoroutineWorker(appContext, workerParams) {
    override suspend fun doWork(): Result {
        val selectedText = inputData.getString("text")?.trim()
        if (selectedText.isNullOrBlank()) {
            return Result.success()
        }

        FirebaseApp.initializeApp(applicationContext) ?: return Result.retry()

        return try {
            val itemId = UUID.randomUUID().toString()
            val title = if (selectedText.length > 80) {
                "${selectedText.take(80)}..."
            } else {
                selectedText
            }

            val data = hashMapOf(
                "type" to "text",
                "title" to title,
                "text" to selectedText,
                "storagePath" to null,
                "fileName" to null,
                "mimeType" to "text/plain",
                "sizeBytes" to selectedText.length,
                "createdAt" to Timestamp.now(),
                "deviceId" to "android",
                "deleted" to false,
            )

            FirebaseFirestore.getInstance()
                .collection("users")
                .document("demo-user")
                .collection("clipboardItems")
                .document(itemId)
                .set(data)
                .await()

            Result.success()
        } catch (_: Exception) {
            Result.retry()
        }
    }
}
