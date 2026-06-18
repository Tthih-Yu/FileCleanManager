package com.example.clean.data

import android.content.ContentValues
import android.content.Context
import android.database.sqlite.SQLiteDatabase
import android.database.sqlite.SQLiteOpenHelper

class ScanIndexDatabase(context: Context) :
    SQLiteOpenHelper(context.applicationContext, DATABASE_NAME, null, DATABASE_VERSION) {

    override fun onCreate(db: SQLiteDatabase) {
        db.execSQL(
            """
            CREATE TABLE files (
                path TEXT PRIMARY KEY NOT NULL,
                name TEXT NOT NULL,
                extension TEXT NOT NULL,
                category TEXT NOT NULL,
                size_bytes INTEGER NOT NULL,
                modified_at INTEGER NOT NULL,
                indexed_at INTEGER NOT NULL
            )
            """.trimIndent()
        )
        db.execSQL("CREATE INDEX files_category_index ON files(category)")
        db.execSQL("CREATE INDEX files_extension_index ON files(extension)")
        db.execSQL("CREATE INDEX files_size_index ON files(size_bytes)")
        db.execSQL("CREATE INDEX files_modified_index ON files(modified_at)")
    }

    override fun onUpgrade(db: SQLiteDatabase, oldVersion: Int, newVersion: Int) {
        db.execSQL("DROP TABLE IF EXISTS files")
        onCreate(db)
    }

    fun replaceFiles(files: List<ScannedFile>) {
        val db = writableDatabase
        db.beginTransaction()
        try {
            db.delete("files", null, null)
            val now = System.currentTimeMillis()
            files.forEach { file ->
                db.insertWithOnConflict(
                    "files",
                    null,
                    ContentValues().apply {
                        put("path", file.path)
                        put("name", file.name)
                        put("extension", file.extension)
                        put("category", file.category.name)
                        put("size_bytes", file.sizeBytes)
                        put("modified_at", file.modifiedAt)
                        put("indexed_at", now)
                    },
                    SQLiteDatabase.CONFLICT_REPLACE
                )
            }
            db.setTransactionSuccessful()
        } finally {
            db.endTransaction()
        }
    }

    private companion object {
        const val DATABASE_NAME = "scan_index.db"
        const val DATABASE_VERSION = 1
    }
}
