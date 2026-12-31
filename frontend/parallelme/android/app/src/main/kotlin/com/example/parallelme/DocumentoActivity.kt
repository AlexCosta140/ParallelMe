package com.example.parallelme

import android.app.Activity
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.pdf.PdfRenderer
import android.os.Bundle
import android.os.ParcelFileDescriptor
import android.view.Gravity
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.Button
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import java.io.File
import java.util.concurrent.Executors
import kotlin.math.min
import kotlin.math.roundToInt

class DocumentoActivity : Activity() {
    private val executor = Executors.newSingleThreadExecutor()
    private var arquivo: File? = null
    private var pdf: PdfRenderer? = null
    private lateinit var pagina: ImageView
    private lateinit var status: TextView
    private lateinit var anterior: Button
    private lateinit var proxima: Button
    private var indice = 0

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val nome = intent.getStringExtra("arquivo")
        if (nome == null || !Regex("previa-[A-Za-z0-9-]+\\.pdf").matches(nome)) {
            finish()
            return
        }
        arquivo = File(File(cacheDir, "previas-midias"), nome)
        val caixa = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        caixa.addView(Button(this).apply {
            text = "Voltar para o anexo"
            setOnClickListener { finish() }
        })
        caixa.addView(TextView(this).apply {
            text = intent.getStringExtra("nome").orEmpty()
            gravity = Gravity.CENTER
        })
        pagina = ImageView(this).apply {
            scaleType = ImageView.ScaleType.FIT_CENTER
            contentDescription = "Página do PDF"
        }
        caixa.addView(pagina, LinearLayout.LayoutParams(MATCH_PARENT, 0, 1f))
        status = TextView(this).apply {
            gravity = Gravity.CENTER
            accessibilityLiveRegion = View.ACCESSIBILITY_LIVE_REGION_POLITE
        }
        caixa.addView(status)
        val controles = LinearLayout(this).apply { gravity = Gravity.CENTER }
        anterior = Button(this).apply {
            text = "Anterior"
            setOnClickListener { renderizar(indice - 1) }
        }
        proxima = Button(this).apply {
            text = "Próxima"
            setOnClickListener { renderizar(indice + 1) }
        }
        controles.addView(anterior)
        controles.addView(proxima)
        caixa.addView(controles, LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT))
        setContentView(caixa)
        renderizar(savedInstanceState?.getInt("pagina") ?: 0)
    }

    private fun abrirPdf(): PdfRenderer {
        val descritor = ParcelFileDescriptor.open(checkNotNull(arquivo), ParcelFileDescriptor.MODE_READ_ONLY)
        return try {
            PdfRenderer(descritor)
        } catch (erro: Exception) {
            descritor.close()
            throw erro
        }
    }

    private fun renderizar(destino: Int) {
        anterior.isEnabled = false
        proxima.isEnabled = false
        status.text = "Abrindo página…"
        executor.execute {
            try {
                val leitor = pdf ?: abrirPdf().also { pdf = it }
                val total = leitor.pageCount
                val desenho = leitor.openPage(destino).use { folha ->
                    val escala = min(1200.0 / folha.width, 1800.0 / folha.height)
                    val largura = (folha.width * escala).roundToInt().coerceAtLeast(1)
                    val altura = (folha.height * escala).roundToInt().coerceAtLeast(1)
                    Bitmap.createBitmap(largura, altura, Bitmap.Config.ARGB_8888).apply {
                        eraseColor(Color.WHITE)
                        folha.render(this, null, null, PdfRenderer.Page.RENDER_MODE_FOR_DISPLAY)
                    }
                }
                runOnUiThread {
                    if (!isDestroyed && !isFinishing) {
                        indice = destino
                        pagina.setImageBitmap(desenho)
                        pagina.contentDescription = "Página ${indice + 1} de $total do PDF"
                        status.text = "${indice + 1} de $total"
                        anterior.isEnabled = indice > 0
                        proxima.isEnabled = indice + 1 < total
                    } else {
                        desenho.recycle()
                    }
                }
            } catch (erro: Exception) {
                runOnUiThread {
                    if (!isDestroyed && !isFinishing) {
                        status.text = "Não foi possível abrir esta página do PDF."
                    }
                }
            }
        }
    }

    override fun onSaveInstanceState(outState: Bundle) {
        outState.putInt("pagina", indice)
        super.onSaveInstanceState(outState)
    }

    override fun onDestroy() {
        val excluir = !isChangingConfigurations
        executor.execute {
            try {
                pdf?.close()
            } finally {
                if (excluir) arquivo?.delete()
            }
        }
        executor.shutdown()
        super.onDestroy()
    }
}
