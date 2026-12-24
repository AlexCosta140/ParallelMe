import 'dart:typed_data';

import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

const _formatosCapa = {'image/png', 'image/jpeg', 'image/webp'};

class CapaHistoria extends StatefulWidget {
  const CapaHistoria({
    super.key,
    required this.api,
    required this.rotaHistoria,
    this.mostrarSemCapa = false,
    this.remover,
  });
  final ParallelMeApi api;
  final String rotaHistoria;
  final bool mostrarSemCapa;
  final VoidCallback? remover;

  @override
  State<CapaHistoria> createState() => _CapaHistoriaState();
}

class _CapaHistoriaState extends State<CapaHistoria> {
  late Future<Uint8List?> _imagem = _carregar();

  Future<Uint8List?> _carregar() async {
    try {
      return await widget.api.visualizarImagemHistoria(
        '${widget.rotaHistoria}/capa',
      );
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  @override
  Widget build(BuildContext context) => FutureBuilder<Uint8List?>(
    future: _imagem,
    builder: (context, estado) {
      if (estado.connectionState != ConnectionState.done) {
        return const LinearProgressIndicator();
      }
      if (estado.hasError) {
        return Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Aviso(erroVisivel(estado.error), erro: true),
            TextButton(
              onPressed: () => setState(() => _imagem = _carregar()),
              child: const Text('Tentar carregar capa novamente'),
            ),
          ],
        );
      }
      final bytes = estado.data;
      if (bytes == null) {
        return widget.mostrarSemCapa
            ? const Aviso('A história ainda está sem capa.')
            : const SizedBox.shrink();
      }
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          ClipRRect(
            borderRadius: BorderRadius.circular(20),
            child: AspectRatio(
              aspectRatio: 16 / 9,
              child: Image.memory(
                bytes,
                fit: BoxFit.cover,
                semanticLabel: 'Capa da história',
                errorBuilder: (context, erro, pilha) => const Center(
                  child: Text('Não foi possível exibir a capa.'),
                ),
              ),
            ),
          ),
          if (widget.remover != null)
            TextButton.icon(
              onPressed: widget.remover,
              icon: const Icon(Icons.hide_image_outlined),
              label: const Text('Remover capa'),
            ),
          const SizedBox(height: 12),
        ],
      );
    },
  );
}

class GerenciarCapaHistoriaTela extends StatefulWidget {
  const GerenciarCapaHistoriaTela({
    super.key,
    required this.api,
    required this.rotaHistoria,
  });
  final ParallelMeApi api;
  final String rotaHistoria;

  @override
  State<GerenciarCapaHistoriaTela> createState() =>
      _GerenciarCapaHistoriaTelaState();
}

class _GerenciarCapaHistoriaTelaState extends State<GerenciarCapaHistoriaTela> {
  int _versao = 0;
  bool _ocupado = false;
  String? _erro;

  Future<void> _alterar(String? id) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final rota = '${widget.rotaHistoria}/capa';
      if (id == null) {
        await widget.api.excluir(rota);
      } else {
        await widget.api.gravar('PUT', '$rota/${Uri.encodeComponent(id)}', {});
      }
      if (mounted) {
        setState(() => _versao++);
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(id == null ? 'Capa removida.' : 'Capa atualizada.'),
          ),
        );
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _remover() async {
    final confirmou = await revisarAcao(
      context,
      titulo: 'Remover a capa',
      item: 'Capa atual da história',
      efeito: 'A imagem continuará disponível nos anexos da história.',
      confirmar: 'Remover capa',
      icone: Icons.image_not_supported_outlined,
    );
    if (mounted && confirmou) await _alterar(null);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Capa da história')),
    body: ListaPaginada(
      api: widget.api,
      rota: '${widget.rotaHistoria}/anexos/midias?categoria=imagem',
      tamanhoPagina: 20,
      versao: _versao,
      vazia:
          'Envie uma imagem PNG, JPEG ou WebP nos arquivos da história para usá-la como capa.',
      cabecalho: [
        CapaHistoria(
          key: ValueKey(_versao),
          api: widget.api,
          rotaHistoria: widget.rotaHistoria,
          mostrarSemCapa: true,
          remover: _ocupado ? null : _remover,
        ),
        if (_ocupado) const LinearProgressIndicator(),
        if (_erro != null) Aviso(_erro!, erro: true),
        const SizedBox(height: 12),
        Text(
          'Escolher imagem dos anexos',
          style: Theme.of(context).textTheme.titleLarge,
        ),
      ],
      montar: (imagens) => Column(
        children: [
          for (final imagem in imagens)
            Card(
              child: ListTile(
                leading: const Icon(Icons.image_outlined, color: ciano),
                title: Text(imagem['nomeOriginal'] as String),
                subtitle: Text(
                  imagem['capa'] == true
                      ? 'Capa atual'
                      : _formatosCapa.contains(imagem['tipoMime'])
                      ? formatarBytes(imagem['tamanhoBytes'] as num)
                      : 'Formato indisponível para capa',
                ),
                onTap:
                    !_ocupado &&
                        imagem['capa'] != true &&
                        _formatosCapa.contains(imagem['tipoMime'])
                    ? () async {
                        final confirmou = await revisarAcao(
                          context,
                          titulo: 'Revisar nova capa da história',
                          item: imagem['nomeOriginal'] as String,
                          efeito:
                              'Este anexo será usado como a capa da história.',
                          confirmar: 'Aplicar capa',
                          icone: Icons.image_outlined,
                        );
                        if (confirmou && context.mounted) {
                          await _alterar(imagem['arquivoId'] as String);
                        }
                      }
                    : null,
                trailing: imagem['capa'] == true
                    ? const Icon(Icons.check_circle_outline_rounded)
                    : null,
              ),
            ),
        ],
      ),
    ),
  );
}
