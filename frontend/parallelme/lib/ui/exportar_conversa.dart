import 'package:file_saver/file_saver.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';

class ExportarConversaTela extends StatefulWidget {
  const ExportarConversaTela({
    super.key,
    required this.api,
    required this.rota,
    this.compartilhamento,
  });
  final ParallelMeApi api;
  final String rota;
  final String? compartilhamento;

  @override
  State<ExportarConversaTela> createState() => _ExportarConversaState();
}

class _ExportarConversaState extends State<ExportarConversaTela> {
  String _formato = 'txt';
  bool _ocupado = false;
  String? _erro;

  Future<void> _baixar() async {
    if (_ocupado) return;
    final formato = _formato;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final rota = Uri(
        path: '${widget.rota}/exportacao',
        queryParameters: {
          'formato': formato,
          if (widget.compartilhamento case final String id)
            'compartilhamentoId': id,
        },
      ).toString();
      final bytes = await widget.api.baixarConversa(rota, formato);
      if (!mounted) return;
      final tipo = switch (formato) {
        'pdf' => 'application/pdf',
        'md' => 'text/markdown',
        _ => 'text/plain',
      };
      final nome =
          'parallelme-conversa-${Uri.parse(widget.rota).pathSegments.last}';
      final destino = kIsWeb
          ? await FileSaver.instance.saveFile(
              name: nome,
              bytes: bytes,
              fileExtension: formato,
              mimeType: MimeType.custom,
              customMimeType: tipo,
            )
          : await FileSaver.instance.saveAs(
              name: nome,
              bytes: bytes,
              fileExtension: formato,
              mimeType: MimeType.custom,
              customMimeType: tipo,
            );
      if (mounted && destino != null && destino.isNotEmpty) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(kIsWeb ? 'Download iniciado.' : 'Arquivo salvo.'),
          ),
        );
      }
    } catch (erro) {
      if (mounted)
        setState(
          () => _erro = erro is ApiFalha && erro.status == 413
              ? 'A conversa excede o limite de exportação da API.'
              : erroVisivel(erro),
        );
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Exportar conversa')),
    body: ColunaCentral(
      largura: 650,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              DropdownButtonFormField<String>(
                initialValue: _formato,
                decoration: const InputDecoration(
                  labelText: 'Formato do arquivo',
                ),
                items: const [
                  DropdownMenuItem(value: 'txt', child: Text('Texto (.txt)')),
                  DropdownMenuItem(value: 'md', child: Text('Markdown (.md)')),
                  DropdownMenuItem(value: 'pdf', child: Text('PDF (.pdf)')),
                ],
                onChanged: _ocupado
                    ? null
                    : (valor) {
                        if (valor != null) setState(() => _formato = valor);
                      },
              ),
              const SizedBox(height: 12),
              FilledButton.icon(
                onPressed: _ocupado ? null : _baixar,
                icon: const Icon(Icons.download_outlined),
                label: const Text('Baixar conversa'),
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
