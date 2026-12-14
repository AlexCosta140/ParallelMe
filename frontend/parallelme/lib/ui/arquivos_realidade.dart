import 'package:file_saver/file_saver.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

class ArquivosRealidadeTela extends StatefulWidget {
  const ArquivosRealidadeTela({
    super.key,
    required this.api,
    required this.rotaVida,
    this.historiaId,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String? historiaId;

  @override
  State<ArquivosRealidadeTela> createState() => _ArquivosRealidadeTelaState();
}

class _ArquivosRealidadeTelaState extends State<ArquivosRealidadeTela> {
  int _versao = 0;

  @override
  Widget build(BuildContext context) {
    final historia = widget.historiaId;
    return Scaffold(
      appBar: AppBar(
        title: Text(
          historia == null ? 'Arquivos da realidade' : 'Arquivos da história',
        ),
        actions: [
          IconButton(
            tooltip: 'Atualizar arquivos',
            onPressed: () => setState(() => _versao++),
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: ListaPaginada(
        api: widget.api,
        rota:
            '${widget.rotaVida}/arquivos${historia == null ? '' : '?historiaId=${Uri.encodeQueryComponent(historia)}'}',
        versao: _versao,
        vazia: 'Nenhum arquivo disponível.',
        montar: (arquivos) => Column(
          children: [
            for (final arquivo in arquivos)
              Card(
                child: ListTile(
                  leading: Icon(
                    arquivo['capa'] == true
                        ? Icons.image_outlined
                        : Icons.attach_file_rounded,
                    color: ciano,
                  ),
                  title: Text(arquivo['nomeOriginal'] as String),
                  subtitle: Text(
                    [
                      if (historia == null) arquivo['historia'] as String,
                      if (arquivo['capa'] == true) 'Capa',
                      formatarBytes(arquivo['tamanhoBytes'] as num),
                    ].join(' · '),
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _ArquivoDetalhe(
                        api: widget.api,
                        rotaVida: widget.rotaVida,
                        arquivo: arquivo,
                      ),
                    ),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _ArquivoDetalhe extends StatefulWidget {
  const _ArquivoDetalhe({
    required this.api,
    required this.rotaVida,
    required this.arquivo,
  });
  final ParallelMeApi api;
  final String rotaVida;
  final Dados arquivo;

  @override
  State<_ArquivoDetalhe> createState() => _ArquivoDetalheState();
}

class _ArquivoDetalheState extends State<_ArquivoDetalhe> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _baixar() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final arquivo = widget.arquivo;
      final bytes = await widget.api.baixarArquivoVida(
        widget.rotaVida,
        arquivo['arquivoId'] as String,
      );
      if (!mounted) return;
      final nomeLimpo = (arquivo['nomeOriginal'] as String)
          .replaceAll(RegExp(r'[<>:"/\\|?*\x00-\x1F\x7F]'), '_')
          .replaceAll(RegExp(r'[. ]+$'), '')
          .trim();
      final nomeSeguro = nomeLimpo.isEmpty ? 'arquivo' : nomeLimpo;
      final ponto = nomeSeguro.lastIndexOf('.');
      final nome = ponto > 0 ? nomeSeguro.substring(0, ponto) : nomeSeguro;
      final extensao = ponto > 0 ? nomeSeguro.substring(ponto + 1) : '';
      final destino = kIsWeb
          ? await FileSaver.instance.saveFile(
              name: nome,
              bytes: bytes,
              fileExtension: extensao,
              mimeType: MimeType.other,
            )
          : await FileSaver.instance.saveAs(
              name: nome,
              bytes: bytes,
              fileExtension: extensao,
              mimeType: MimeType.other,
            );
      if (mounted && destino != null && destino.isNotEmpty) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(kIsWeb ? 'Download iniciado.' : 'Arquivo salvo.'),
          ),
        );
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final arquivo = widget.arquivo;
    return Scaffold(
      appBar: AppBar(title: const Text('Detalhe do arquivo')),
      body: ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                SelectableText(
                  arquivo['nomeOriginal'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                Text("História · ${arquivo['historia']}"),
                Text(
                  arquivo['capa'] == true
                      ? 'Capa da história'
                      : 'Anexo da história',
                ),
                Text(
                  "Tamanho · ${formatarBytes(arquivo['tamanhoBytes'] as num)}",
                ),
                Text("Formato · ${arquivo['tipoMime']}"),
                Text(
                  "Enviado em ${horarioFormatado(context, arquivo['dataUpload'] as String)}",
                ),
                const SizedBox(height: 12),
                FilledButton.icon(
                  onPressed: _ocupado ? null : _baixar,
                  icon: const Icon(Icons.download_rounded),
                  label: Text(_ocupado ? 'Baixando…' : 'Baixar arquivo'),
                ),
              ],
            ),
          ),
          if (_ocupado) const LinearProgressIndicator(),
          if (_erro != null) Aviso(_erro!, erro: true),
        ],
      ),
    );
  }
}
