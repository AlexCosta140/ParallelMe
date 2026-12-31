package com.example.parallelme

import android.app.Activity
import android.app.AlertDialog
import android.graphics.Color
import android.os.Bundle
import android.view.Gravity
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.Button
import android.widget.LinearLayout
import android.widget.MediaController
import android.widget.TextView
import android.widget.VideoView
import java.io.File

class ReproducaoActivity : Activity() {
    private var arquivo: File? = null
    private var player: VideoView? = null
    private var controles: MediaController? = null
    private var emPrimeiroPlano = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val nomeArquivo = intent.getStringExtra("arquivo")
        if (nomeArquivo == null || !Regex("previa-[A-Za-z0-9-]+\\.(wav|mp3|m4a|mp4)").matches(nomeArquivo)) {
            finish()
            return
        }
        val midia = File(File(cacheDir, "previas-midias"), nomeArquivo)
        if (!midia.isFile) {
            finish()
            return
        }
        arquivo = midia

        val audio = intent.getBooleanExtra("audio", false)
        val caixa = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Color.BLACK)
        }
        caixa.addView(Button(this).apply {
            text = "Voltar para o anexo"
            setOnClickListener { finish() }
        }, LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT))
        caixa.addView(TextView(this).apply {
            text = intent.getStringExtra("nome").orEmpty()
            setTextColor(Color.WHITE)
            gravity = Gravity.CENTER
            setPadding(16, 16, 16, 16)
        }, LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT))

        val playerLocal = VideoView(this)
        player = playerLocal
        val controlesLocais = MediaController(this)
        controles = controlesLocais
        playerLocal.setMediaController(controlesLocais)
        playerLocal.contentDescription = if (audio) "Reprodutor de áudio" else "Reprodutor de vídeo"
        playerLocal.setOnPreparedListener {
            if (emPrimeiroPlano) {
                playerLocal.start()
                controlesLocais.show()
            }
        }
        playerLocal.setOnErrorListener { _, _, _ ->
            if (!isFinishing) {
                AlertDialog.Builder(this)
                    .setMessage("Não foi possível reproduzir este arquivo.")
                    .setPositiveButton("Voltar") { _, _ -> finish() }
                    .setOnCancelListener { finish() }
                    .show()
            }
            true
        }
        caixa.addView(playerLocal, LinearLayout.LayoutParams(MATCH_PARENT, 0, 1f))
        setContentView(caixa)
        playerLocal.setVideoPath(midia.path)
    }

    override fun onResume() {
        super.onResume()
        emPrimeiroPlano = true
    }

    override fun onPause() {
        emPrimeiroPlano = false
        player?.pause()
        super.onPause()
    }

    override fun onDestroy() {
        controles?.hide()
        player?.stopPlayback()
        if (!isChangingConfigurations) arquivo?.delete()
        super.onDestroy()
    }
}
