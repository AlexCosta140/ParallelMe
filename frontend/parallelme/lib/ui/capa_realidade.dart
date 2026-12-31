import 'dart:typed_data';

import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

class CapaRealidade extends StatefulWidget {
  const CapaRealidade({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.altura,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final double altura;

  @override
  State<CapaRealidade> createState() => _CapaRealidadeState();
}

class _CapaRealidadeState extends State<CapaRealidade> {
  late final Future<Uint8List> _imagem = widget.api.visualizarImagemHistoria(
    '${widget.rotaVida}/capa',
  );

  @override
  Widget build(BuildContext context) => FutureBuilder<Uint8List>(
    future: _imagem,
    builder: (context, estado) {
      final bytes = estado.data;
      if (bytes == null) return const SizedBox.shrink();
      return Padding(
        padding: const EdgeInsets.only(bottom: 12),
        child: ClipRRect(
          borderRadius: BorderRadius.circular(16),
          child: Image.memory(
            bytes,
            width: double.infinity,
            height: widget.altura,
            fit: BoxFit.cover,
            semanticLabel: 'Capa da realidade',
            errorBuilder: (_, _, _) => const SizedBox.shrink(),
          ),
        ),
      );
    },
  );
}

class EditarCapaRealidadeTela extends StatefulWidget {
  const EditarCapaRealidadeTela({
    super.key,
    required this.api,
    required this.rotaVida,
  });
  final ParallelMeApi api;
  final String rotaVida;

  @override
  State<EditarCapaRealidadeTela> createState() =>
      _EditarCapaRealidadeTelaState();
}

class _EditarCapaRealidadeTelaState extends State<EditarCapaRealidadeTela> {
  late Future<Dados> _vida = _carregar();
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() => widget.api.obter(widget.rotaVida);

  Future<void> _alterar(
    Dados vida,
    ({String historiaId, String arquivoId})? origem,
  ) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final versao = vida['versaoRegistro'] as String;
      if (origem == null) {
        await widget.api.removerCapaVida(widget.rotaVida, versao);
      } else {
        await widget.api.gravar('PUT', '${widget.rotaVida}/capa', {
          'historiaId': origem.historiaId,
          'arquivoId': origem.arquivoId,
          'versaoRegistro': versao,
        });
      }
      if (mounted) {
        setState(() => _vida = _carregar());
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              origem == null ? 'Capa removida.' : 'Capa atualizada.',
            ),
          ),
        );
      }
    } catch (erro) {
      if (mounted) {
        setState(() {
          if (erro is ApiFalha && erro.codigo == 'VIDA_VERSAO_DESATUALIZADA') {
            _vida = _carregar();
            _erro =
                'A realidade foi atualizada. Revise a capa atual e tente novamente.';
          } else {
            _erro = erroVisivel(erro);
          }
        });
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _escolher(Dados vida) async {
    final origem = await Navigator.of(context)
        .push<({String historiaId, String arquivoId})>(
          MaterialPageRoute(
            builder: (_) =>
                _HistoriasParaCapa(api: widget.api, rotaVida: widget.rotaVida),
          ),
        );
    if (!mounted || origem == null || _ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar nova capa da realidade',
      item: vida['nome'] as String,
      efeito: 'A imagem escolhida nos anexos da história será exibida no portal desta realidade.',
      confirmar: 'Aplicar capa',
      icone: Icons.image_outlined,
    );
    if (confirmou && mounted) await _alterar(vida, origem);
  }

  Future<void> _remover(Dados vida) async {
    final confirmou = await revisarAcao(
      context,
      titulo: 'Remover capa da realidade',
      item: vida['nome'] as String,
      efeito: 'A imagem continuará nos arquivos da história de origem.',
      confirmar: 'Remover capa',
      icone: Icons.image_not_supported_outlined,
    );
    if (mounted && confirmou) await _alterar(vida, null);
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Capa da realidade')),
      body: Leitura(
        futuro: _vida,
        recarregar: () => setState(() => _vida = _carregar()),
        montar: (vida) {
          final temCapa = vida['imagemCapaUrl'] != null;
          final podeEditar =
              vida['souProprietario'] == true &&
              vida['statusVida'] == 1 &&
              !_ocupado;
          return ColunaCentral(
            largura: 760,
            children: [
              if (temCapa)
                CapaRealidade(
                  key: ValueKey(vida['versaoRegistro']),
                  api: widget.api,
                  rotaVida: widget.rotaVida,
                  altura: 240,
                )
              else
                const Aviso('Esta realidade ainda está sem capa.'),
              if (_erro != null) Aviso(_erro!, erro: true),
              if (_ocupado) const LinearProgressIndicator(),
              const SizedBox(height: 12),
              Wrap(
                spacing: 8,
                children: [
                  FilledButton.icon(
                    onPressed: podeEditar ? () => _escolher(vida) : null,
                    icon: const Icon(Icons.photo_library_outlined),
                    label: const Text(
                      'Escolher imagem de uma história compartilhada',
                    ),
                  ),
                  if (temCapa)
                    OutlinedButton(
                      onPressed: podeEditar ? () => _remover(vida) : null,
                      child: const Text('Remover capa'),
                    ),
                ],
              ),
            ],
          );
        },
      ),
    ),
  );
}

class _HistoriasParaCapa extends StatelessWidget {
  const _HistoriasParaCapa({required this.api, required this.rotaVida});
  final ParallelMeApi api;
  final String rotaVida;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Escolher história')),
    body: ListaPaginada(
      api: api,
      rota: '$rotaVida/historias',
      tamanhoPagina: 20,
      vazia: 'Nenhuma história disponível.',
      montar: (historias) => Column(
        children: [
          if (!historias.any((item) => item['visibilidade'] == 1))
            const Aviso('Nenhuma história compartilhada nesta página.'),
          for (final item in historias)
            if (item['visibilidade'] == 1)
              Card(
                child: ListTile(
                  title: Text(item['titulo'] as String),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () async {
                    final historiaId = item['historiaId'] as String;
                    final arquivoId = await Navigator.of(context).push<String>(
                      MaterialPageRoute(
                        builder: (_) => _ImagensParaCapa(
                          api: api,
                          rotaHistoria: '$rotaVida/historias/$historiaId',
                        ),
                      ),
                    );
                    if (context.mounted && arquivoId != null) {
                      Navigator.of(
                        context,
                      ).pop((historiaId: historiaId, arquivoId: arquivoId));
                    }
                  },
                ),
              ),
        ],
      ),
    ),
  );
}

class _ImagensParaCapa extends StatelessWidget {
  const _ImagensParaCapa({required this.api, required this.rotaHistoria});
  final ParallelMeApi api;
  final String rotaHistoria;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Escolher imagem')),
    body: ListaPaginada(
      api: api,
      rota: '$rotaHistoria/anexos/midias?categoria=imagem',
      tamanhoPagina: 20,
      vazia: 'Nenhuma imagem disponível nesta história.',
      montar: (imagens) => Column(
        children: [
          for (final imagem in imagens)
            Card(
              child: ListTile(
                leading: const Icon(Icons.image_outlined, color: ciano),
                title: Text(imagem['nomeOriginal'] as String),
                subtitle: Text(formatarBytes(imagem['tamanhoBytes'] as num)),
                onTap: () =>
                    Navigator.of(context).pop(imagem['arquivoId'] as String),
              ),
            ),
        ],
      ),
    ),
  );
}
