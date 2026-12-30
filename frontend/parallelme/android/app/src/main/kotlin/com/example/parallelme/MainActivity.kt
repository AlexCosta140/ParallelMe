package com.example.parallelme

import android.content.Intent
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel
import java.io.File

class MainActivity : FlutterActivity() {
    private val vozTravessia by lazy { VozTravessia(this) }

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "parallelme/travessia")
            .setMethodCallHandler(vozTravessia::tratar)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "parallelme/reproducao")
            .setMethodCallHandler { call, result ->
                if (call.method != "abrir") {
                    result.notImplemented()
                    return@setMethodCallHandler
                }
                val bytes = call.argument<ByteArray>("bytes")
                val formato = call.argument<String>("formato")
                val extensao = extensoesMidia[formato]
                if (bytes == null || bytes.size !in 1..10_485_760 || extensao == null) {
                    result.error("MIDIA_INVALIDA", null, null)
                    return@setMethodCallHandler
                }
                val nome = call.argument<String>("nome").orEmpty()
                Thread {
                    val arquivo = runCatching {
                        val diretorio = File(cacheDir, "previas-midias").apply { mkdirs() }
                        diretorio.listFiles()?.filter {
                            it.name.startsWith("previa-") &&
                                System.currentTimeMillis() - it.lastModified() > 24 * 60 * 60 * 1000L
                        }?.forEach { it.delete() }
                        val temporario = File.createTempFile("previa-", extensao, diretorio)
                        try {
                            temporario.writeBytes(bytes)
                            temporario
                        } catch (erro: Exception) {
                            temporario.delete()
                            throw erro
                        }
                    }.getOrNull()
                    runOnUiThread {
                        if (arquivo == null || isFinishing || isDestroyed) {
                            arquivo?.delete()
                            result.error("MIDIA_INDISPONIVEL", null, null)
                        } else {
                            try {
                                val destino = if (formato == "application/pdf") {
                                    DocumentoActivity::class.java
                                } else {
                                    ReproducaoActivity::class.java
                                }
                                startActivity(Intent(this, destino).apply {
                                    putExtra("arquivo", arquivo.name)
                                    putExtra("nome", nome)
                                    putExtra("audio", formato != "video/mp4")
                                })
                                result.success(null)
                            } catch (erro: Exception) {
                                arquivo.delete()
                                result.error("MIDIA_INDISPONIVEL", null, null)
                            }
                        }
                    }
                }.start()
            }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (requestCode == VozTravessia.PEDIR_MICROFONE) {
            vozTravessia.permissao(grantResults)
        }
    }

    override fun onDestroy() {
        vozTravessia.fechar()
        super.onDestroy()
    }

    private companion object {
        val extensoesMidia = mapOf(
            "audio/wav" to ".wav",
            "audio/mpeg" to ".mp3",
            "audio/mp4" to ".m4a",
            "video/mp4" to ".mp4",
            "application/pdf" to ".pdf",
        )
    }
}
