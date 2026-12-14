import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'conversa_sala.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

class ConversasTela extends StatefulWidget {
  const ConversasTela({
    super.key,
    required this.api,
    required this.vidaId,
    required this.vidaNome,
    required this.usuarioId,
    required this.edita,
  });

  final ParallelMeApi api;
  final String vidaId;
  final String vidaNome;
  final String usuarioId;
  final bool edita;

  @override
  State<ConversasTela> createState() => _ConversasTelaState();
}

class _ConversasTelaState extends State<ConversasTela> {
  String get _rota => 'api/vidas/${widget.vidaId}/conversas';
  bool _somenteFavoritas = false;
  bool _criando = false;
  int _versao = 0;
  String? _erro;

  Future<void> _criar() async {
    if (_criando) return;
    setState(() {
      _criando = true;
      _erro = null;
    });
    try {
      final nova = objeto(await widget.api.gravar('POST', _rota, {}));
      if (mounted)
        await _abrir({
          ...nova,
          'iniciadaPorUsuarioId': widget.usuarioId,
          'statusConversa': 1,
        });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _criando = false);
    }
  }

  Future<void> _abrir(Dados item) async {
    final compartilhamento = item['compartilhamentoId'] as String?;
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => ConversaSala(
          api: widget.api,
          rota: '$_rota/${item['conversaId']}',
          item: item,
          proprietaria:
              compartilhamento == null &&
              item['iniciadaPorUsuarioId'] == widget.usuarioId,
          edita: widget.edita,
          vidaNome: widget.vidaNome,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Conversas com IA')),
    body: ListaPaginada(
      api: widget.api,
      rota: _somenteFavoritas ? '$_rota?somenteFavoritas=true' : _rota,
      versao: _versao,
      vazia: _somenteFavoritas
          ? 'Nenhuma conversa favoritada.'
          : 'Ainda não há conversas nesta realidade.',
      cabecalho: [
        ClipRRect(
          borderRadius: BorderRadius.circular(24),
          child: Stack(
            children: [
              const Positioned.fill(
                child: ArteOrbital(alinhamento: Alignment(.8, -.25)),
              ),
              const Positioned.fill(
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    gradient: LinearGradient(
                      colors: [Color(0xF6030612), Color(0x70030612)],
                    ),
                  ),
                ),
              ),
              Container(
                padding: const EdgeInsets.all(26),
                width: double.infinity,
                decoration: BoxDecoration(
                  border: Border.all(color: borda),
                  borderRadius: BorderRadius.circular(24),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(widget.vidaNome, style: const TextStyle(color: ciano)),
                    const SizedBox(height: 8),
                    Text(
                      'Seu eu paralelo',
                      style: Theme.of(context).textTheme.headlineMedium
                          ?.copyWith(color: const Color(0xFFEEF4FF)),
                    ),
                    const SizedBox(height: 10),
                    const Text(
                      'Retome uma conversa ou abra um novo diálogo.',
                      style: TextStyle(color: Color(0xFFEEF4FF)),
                    ),
                    if (widget.edita) ...[
                      const SizedBox(height: 16),
                      FilledButton.icon(
                        onPressed: _criando ? null : _criar,
                        icon: const Icon(Icons.add_comment_outlined),
                        label: Text(
                          _criando ? 'Abrindo conversa…' : 'Nova conversa',
                        ),
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 16),
        if (_erro != null) ...[
          Aviso(_erro!, erro: true),
          const SizedBox(height: 14),
        ],
        Align(
          alignment: Alignment.centerLeft,
          child: FilterChip(
            avatar: const Icon(Icons.star_outline_rounded),
            label: const Text('Favoritas'),
            selected: _somenteFavoritas,
            onSelected: (valor) => setState(() => _somenteFavoritas = valor),
          ),
        ),
        const SizedBox(height: 14),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Card(
                child: ListTile(
                  leading: const Icon(Icons.forum_outlined, color: violeta),
                  title: Text(
                    tituloConversa(item),
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                  ),
                  subtitle: Text(
                    [
                      rotuloAcessoConversa(item),
                      if (item['dataReferencia'] case final String data)
                        horarioFormatado(context, data),
                    ].join(' · '),
                  ),
                  trailing: Icon(
                    item['favorita'] == true
                        ? Icons.star_rounded
                        : Icons.chevron_right_rounded,
                    color: item['favorita'] == true ? ambarMissao : mutado,
                  ),
                  onTap: _criando ? null : () => _abrir(item),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
