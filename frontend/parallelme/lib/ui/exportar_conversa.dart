import 'dart:convert';

import 'package:file_saver/file_saver.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'leitor_nativo.dart';

part 'trecho_conversa.dart';

class ExportarConversaTela extends StatefulWidget {
  const ExportarConversaTela({
    super.key,
    required this.api,
    required this.rota,
    this.compartilhamento,
    this.trechoInicial,
    this.tituloConversa,
  });
  final ParallelMeApi api;
  final String rota;
  final String? compartilhamento;
  final (int, int)? trechoInicial;
  final String? tituloConversa;

  @override
  State<ExportarConversaTela> createState() => _ExportarConversaState();
}

class _ExportarConversaState extends State<ExportarConversaTela> {
  String _formato = 'txt';
  late (int, int)? _trecho = widget.trechoInicial;
  bool _ocupado = false;
  String? _erro;

  Future<void> _selecionarTrecho() async {
    final trecho = await Navigator.of(context).push<(int, int)>(
      MaterialPageRoute(
        builder: (_) => _TrechoConversaTela(
          api: widget.api,
          rota: widget.rota,
          compartilhamento: widget.compartilhamento,
          inicial: _trecho,
        ),
      ),
    );
    if (mounted && trecho != null) setState(() => _trecho = trecho);
  }

  Future<void> _baixar({bool previa = false}) async {
    if (_ocupado) return;
    final formato = _formato;
    final trecho = _trecho;
    if (!previa) {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar download da conversa',
        item: trecho == null ? 'Conversa disponível' : 'Trecho selecionado',
        efeito: 'O arquivo poderá ser acessado no local onde você o salvar.',
        confirmar: 'Baixar conversa',
        icone: Icons.download_outlined,
        dados: [
          ('Formato', formato.toUpperCase()),
          if (trecho != null) ('Mensagens', '${trecho.$1} até ${trecho.$2}'),
        ],
      );
      if (!confirmou || !mounted || _ocupado) return;
    }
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
          if (trecho != null) ...{'de': '${trecho.$1}', 'ate': '${trecho.$2}'},
        },
      ).toString();
      final bytes = await widget.api.baixarConversa(rota, formato);
      if (!mounted || !widget.api.autenticado) return;
      final id = Uri.parse(widget.rota).pathSegments.last;
      final sufixo = trecho == null ? '' : '-${trecho.$1}-${trecho.$2}';
      final nome = 'parallelme-conversa-$id$sufixo';
      if (previa) {
        if (formato == 'pdf') {
          await abrirArquivoNativo(bytes, 'application/pdf', '$nome.pdf');
        } else {
          final texto = utf8.decode(bytes);
          await Navigator.of(context).push<void>(
            MaterialPageRoute(
              builder: (_) => _PreviaExportacaoConversa(
                texto: texto,
                formato: formato,
                trecho: trecho,
                salvar: (context) =>
                    _salvarConversa(context, nome, bytes, formato),
              ),
            ),
          );
        }
      } else {
        await _salvarConversa(context, nome, bytes, formato);
      }
    } on PlatformException {
      if (mounted)
        setState(() => _erro = 'O dispositivo não conseguiu abrir o PDF.');
    } on MissingPluginException {
      if (mounted)
        setState(
          () => _erro = 'A prévia PDF está indisponível. Você ainda pode baixar a conversa.',
        );
    } on FormatException {
      if (mounted)
        setState(() => _erro = 'A API retornou um arquivo de texto inválido.');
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
              if (widget.tituloConversa case final String titulo) ...[
                Text(titulo, style: Theme.of(context).textTheme.titleLarge),
                const SizedBox(height: 14),
              ],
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
              const SizedBox(height: 16),
              Text(
                _trecho == null ? 'Conversa completa' : _rotuloTrecho(_trecho!),
              ),
              Wrap(
                spacing: 12,
                runSpacing: 8,
                children: [
                  OutlinedButton(
                    onPressed: _ocupado ? null : _selecionarTrecho,
                    child: Text(
                      _trecho == null ? 'Escolher trecho' : 'Alterar trecho',
                    ),
                  ),
                  if (_trecho != null)
                    TextButton(
                      onPressed: _ocupado
                          ? null
                          : () => setState(() => _trecho = null),
                      child: const Text('Usar conversa completa'),
                    ),
                ],
              ),
              const SizedBox(height: 12),
              if (_formato != 'pdf' || reproducaoNativaDisponivel)
                OutlinedButton.icon(
                  onPressed: _ocupado ? null : () => _baixar(previa: true),
                  icon: const Icon(Icons.visibility_outlined),
                  label: const Text('Visualizar exportação'),
                ),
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

Future<void> _salvarConversa(
  BuildContext context,
  String nome,
  Uint8List bytes,
  String formato,
) async {
  final tipo = switch (formato) {
    'pdf' => 'application/pdf',
    'md' => 'text/markdown',
    _ => 'text/plain',
  };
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
  if (context.mounted && destino != null && destino.isNotEmpty) {
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(kIsWeb ? 'Download iniciado.' : 'Arquivo salvo.')),
    );
  }
}
