package com.example.universal_copy_app

import android.app.Activity
import android.content.Intent
import android.os.Bundle
import android.widget.Toast
import androidx.work.Data
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.WorkManager

class ShareTextActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        val sharedText = intent
            ?.getCharSequenceExtra(Intent.EXTRA_TEXT)
            ?.toString()
            ?.trim()

        if (!sharedText.isNullOrBlank()) {
            val request = OneTimeWorkRequestBuilder<UniversalCopyTextWorker>()
                .setInputData(Data.Builder().putString("text", sharedText).build())
                .build()

            WorkManager.getInstance(applicationContext).enqueue(request)
            Toast.makeText(this, "Sending to Universal Clipboard", Toast.LENGTH_SHORT).show()
        }

        finish()
    }
}
