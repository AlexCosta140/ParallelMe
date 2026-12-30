package com.example.parallelme

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import android.speech.tts.TextToSpeech
import io.flutter.plugin.common.MethodCall
import io.flutter.plugin.common.MethodChannel

internal class VozTravessia(private val activity: MainActivity) {
    private val main = Handler(Looper.getMainLooper())
    private var reconhecimento: SpeechRecognizer? = null
    private var ditado: MethodChannel.Result? = null
    private var leitor: TextToSpeech? = null
    private var leitura: MethodChannel.Result? = null
    private var versao = 0
    private val limite = Runnable { terminarDitado(null) }
    private val limiteLeitura = Runnable { terminarLeitura(false) }

    fun tratar(call: MethodCall, result: MethodChannel.Result) {
        when (call.method) {
            "ditar" -> ditar(result)
            "ouvir" -> ouvir(call.arguments as? String, result)
            "fechar" -> {
                fechar()
                result.success(null)
            }
            else -> result.notImplemented()
        }
    }

    private fun ditar(result: MethodChannel.Result) {
        if (Build.VERSION.SDK_INT < 31 ||
            ditado != null ||
            !SpeechRecognizer.isOnDeviceRecognitionAvailable(activity)
        ) {
            result.success(null)
            return
        }
        fecharLeitor()
        ditado = result
        if (activity.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            activity.requestPermissions(arrayOf(Manifest.permission.RECORD_AUDIO), PEDIR_MICROFONE)
        } else {
            iniciarDitado()
        }
    }

    fun permissao(grants: IntArray) {
        if (ditado == null) return
        if (grants.firstOrNull() == PackageManager.PERMISSION_GRANTED) {
            iniciarDitado()
        } else {
            terminarDitado(null)
        }
    }

    private fun iniciarDitado() {
        if (Build.VERSION.SDK_INT < 31) {
            terminarDitado(null)
            return
        }
        try {
            val sessao = SpeechRecognizer.createOnDeviceSpeechRecognizer(activity)
            reconhecimento = sessao
            sessao.setRecognitionListener(object : RecognitionListener {
                override fun onReadyForSpeech(params: Bundle?) = Unit
                override fun onBeginningOfSpeech() = Unit
                override fun onRmsChanged(rmsdB: Float) = Unit
                override fun onBufferReceived(buffer: ByteArray?) = Unit
                override fun onEndOfSpeech() = Unit
                override fun onPartialResults(partialResults: Bundle?) = Unit
                override fun onEvent(eventType: Int, params: Bundle?) = Unit
                override fun onError(error: Int) {
                    if (reconhecimento === sessao) terminarDitado(null)
                }
                override fun onResults(results: Bundle?) {
                    if (reconhecimento === sessao) {
                        terminarDitado(
                            results?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()
                        )
                    }
                }
            })
            main.postDelayed(limite, 15_000L)
            sessao.startListening(Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
                putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
                putExtra(RecognizerIntent.EXTRA_LANGUAGE, "pt-BR")
                putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE, true)
                putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1)
            })
        } catch (_: Exception) {
            terminarDitado(null)
        }
    }

    private fun terminarDitado(texto: String?) {
        main.removeCallbacks(limite)
        val retorno = ditado
        val sessao = reconhecimento
        ditado = null
        reconhecimento = null
        sessao?.destroy()
        retorno?.success(texto?.take(260))
    }

    private fun ouvir(texto: String?, result: MethodChannel.Result) {
        if (texto.isNullOrBlank() || ditado != null) {
            result.success(false)
            return
        }
        fecharLeitor()
        leitura = result
        main.postDelayed(limiteLeitura, 8_000L)
        val solicitacao = versao
        leitor = TextToSpeech(activity.applicationContext) { status ->
            main.post {
                if (solicitacao != versao || leitura == null) return@post
                val engine = leitor
                val voz = if (status == TextToSpeech.SUCCESS) {
                    engine?.voices?.firstOrNull {
                        !it.isNetworkConnectionRequired &&
                            TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED !in it.features.orEmpty() &&
                            it.locale.language == "pt"
                    }
                } else null
                val iniciou = voz != null && engine != null &&
                    engine.setVoice(voz) == TextToSpeech.SUCCESS &&
                    engine.speak(texto.take(2000), TextToSpeech.QUEUE_FLUSH, null, "travessia") ==
                        TextToSpeech.SUCCESS
                terminarLeitura(iniciou)
            }
        }
    }

    private fun terminarLeitura(valor: Boolean) {
        main.removeCallbacks(limiteLeitura)
        val pendente = leitura
        leitura = null
        pendente?.success(valor)
    }

    private fun fecharLeitor() {
        versao++
        terminarLeitura(false)
        leitor?.stop()
        leitor?.shutdown()
        leitor = null
    }

    fun fechar() {
        terminarDitado(null)
        fecharLeitor()
    }

    companion object {
        const val PEDIR_MICROFONE = 2471
    }
}
