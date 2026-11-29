package com.aulacheck.aulacheck

import android.content.ContentValues
import android.os.Build
import android.provider.MediaStore
import io.flutter.embedding.android.FlutterFragmentActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterFragmentActivity() {
    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        // Guarda un archivo directamente en la carpeta pública "Descargas" (Android 10+, sin permisos).
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "aulacheck/descargas")
            .setMethodCallHandler { call, result ->
                if (call.method != "guardar") {
                    result.notImplemented()
                    return@setMethodCallHandler
                }
                val nombre = call.argument<String>("nombre")
                val bytes = call.argument<ByteArray>("bytes")
                val tipo = call.argument<String>("tipo") ?: "text/csv"
                if (nombre == null || bytes == null || Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) {
                    result.error("NO_DISPONIBLE", "Guardado directo no disponible.", null)
                    return@setMethodCallHandler
                }
                try {
                    val valores = ContentValues().apply {
                        put(MediaStore.Downloads.DISPLAY_NAME, nombre)
                        put(MediaStore.Downloads.MIME_TYPE, tipo)
                        put(MediaStore.Downloads.IS_PENDING, 1)
                    }
                    val resolver = contentResolver
                    val uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, valores)
                        ?: throw IllegalStateException("Sin destino")
                    resolver.openOutputStream(uri)?.use { it.write(bytes) }
                        ?: throw IllegalStateException("Sin salida")
                    valores.clear()
                    valores.put(MediaStore.Downloads.IS_PENDING, 0)
                    resolver.update(uri, valores, null, null)
                    result.success("Descargas/$nombre")
                } catch (e: Exception) {
                    result.error("ERROR_GUARDADO", "No se pudo guardar el archivo.", null)
                }
            }
    }
}
