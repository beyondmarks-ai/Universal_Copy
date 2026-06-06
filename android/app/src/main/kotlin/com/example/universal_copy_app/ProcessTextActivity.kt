package com.example.universal_copy_app

import android.app.Activity
import android.os.Bundle
import android.widget.Toast
import androidx.work.Data
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.WorkManager

class ProcessTextActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        val selectedText = intent
            ?.getCharSequenceExtra(android.content.Intent.EXTRA_PROCESS_TEXT)
            ?.toString()
            ?.trim()

        if (!selectedText.isNullOrBlank()) {
            val request = OneTimeWorkRequestBuilder<UniversalCopyTextWorker>()
                .setInputData(Data.Builder().putString("text", selectedText).build())
                .build()

            WorkManager.getInstance(applicationContext).enqueue(request)
            Toast.makeText(this, "Sending to Universal Clipboard", Toast.LENGTH_SHORT).show()
        }

        finish()
    }
}
