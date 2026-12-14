import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';

class ChipsMemoriasResposta extends StatefulWidget {
  const ChipsMemoriasResposta({
    super.key,
    required this.api,
    required this.rota,
    required this.rotaConversa,
    required this.podeBloquear,
  });

  final ParallelMeApi api;
  final String rota;
  final String rotaConversa;
  final bool podeBloquear;

  @override
  State<ChipsMemoriasResposta> createState() => _ChipsMemoriasRespostaState();
}

class _ChipsMemoriasRespostaState extends State<ChipsMemoriasResposta> {
  late final _dados = widget.api.listar(widget.rota);

  void _abrir() => Navigator.of(context).push<void>(
    MaterialPageRoute(
      builder: (_) => MemoriasConversaTela(
        api: widget.api,
        rota: widget.rotaConversa,
        rastreio: widget.rota,
        edita: widget.podeBloquear,
      ),
    ),
  );

  @override
  Widget build(BuildContext context) => FutureBuilder(
    future: _dados,
    builder: (context, estado) {
      if (estado.hasError)
        return TextButton.icon(
          onPressed: _abrir,
          icon: const Icon(Icons.psychology_alt_outlined),
          label: const Text('Consultar memórias da resposta'),
        );
      final registros = estado.data;
      if (registros == null || registros.isEmpty)
        return const SizedBox.shrink();
      return Wrap(
        spacing: 6,
        runSpacing: 5,
        children: [
          for (final memoria in registros.take(3))
            ActionChip(
              avatar: const Icon(Icons.psychology_alt_outlined, size: 16),
              label: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 175),
                child: Text(
                  memoria['tituloMemoriaUtilizada'] as String,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                ),
              ),
              onPressed: _abrir,
            ),
          if (registros.length > 3)
            ActionChip(label: const Text('Ver todas'), onPressed: _abrir),
        ],
      );
    },
  );
}

class MemoriasConversaTela extends StatefulWidget {
  const MemoriasConversaTela({
    super.key,
    required this.api,
    required this.rota,
    required this.edita,
    this.rastreio,
    this.bloqueadas = false,
  });

  final ParallelMeApi api;
  final String rota;
  final String? rastreio;
  final bool edita;
  final bool bloqueadas;

  @override
  State<MemoriasConversaTela> createState() => _MemoriasConversaTelaState();
}

class _MemoriasConversaTelaState extends State<MemoriasConversaTela> {
  late bool _bloqueadas = widget.bloqueadas;
  final _bloqueiosRegistrados = <String>{};
  bool _gravando = false;
  int _versao = 0;
  String? _erro;

  Future<void> _alterar(String id, bool bloquear) async {
    if (_gravando) return;
    setState(() {
      _gravando = true;
      _erro = null;
    });
    try {
      final rota = '${widget.rota}/memorias/bloqueadas/$id';
      if (bloquear) {
        await widget.api.gravar('PUT', rota, {});
      } else {
        await widget.api.excluir(rota);
      }
      if (mounted)
        setState(() {
          if (widget.rastreio != null) {
            _bloqueiosRegistrados.add(id);
          } else {
            _versao++;
          }
        });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _gravando = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final rastreando = widget.rastreio != null;
    return Scaffold(
      appBar: AppBar(
        title: Text(
          rastreando ? 'Memórias da resposta' : 'Memórias da conversa',
        ),
      ),
      body: ListaPaginada(
        api: widget.api,
        rota:
            widget.rastreio ??
            '${widget.rota}/memorias/${_bloqueadas ? 'bloqueadas' : 'disponiveis'}',
        versao: _versao,
        vazia: rastreando
            ? 'A API não retornou memórias associadas a esta resposta.'
            : _bloqueadas
            ? 'Nenhuma memória bloqueada nesta conversa.'
            : 'Nenhuma memória disponível nesta conversa.',
        cabecalho: [
          if (!rastreando && !widget.bloqueadas) ...[
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                ChoiceChip(
                  label: const Text('Disponíveis'),
                  selected: !_bloqueadas,
                  onSelected: _gravando
                      ? null
                      : (_) => setState(() {
                          _bloqueadas = false;
                          _erro = null;
                        }),
                ),
                ChoiceChip(
                  label: const Text('Bloqueadas'),
                  selected: _bloqueadas,
                  onSelected: _gravando
                      ? null
                      : (_) => setState(() {
                          _bloqueadas = true;
                          _erro = null;
                        }),
                ),
              ],
            ),
            const SizedBox(height: 12),
          ],
          if (widget.edita) ...[
            const Aviso(
              'O bloqueio vale para as próximas respostas desta conversa.',
            ),
            const SizedBox(height: 12),
          ],
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: PainelCosmos(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        (rastreando
                                ? item['tituloMemoriaUtilizada']
                                : item['titulo'])
                            as String,
                        style: Theme.of(context).textTheme.titleMedium,
                      ),
                      if (item['versaoMemoriaUtilizada'] case final int versao)
                        Text(
                          'Versão consultada $versao',
                          style: TextStyle(
                            color: Theme.of(
                              context,
                            ).colorScheme.onSurfaceVariant,
                          ),
                        ),
                      if (widget.edita)
                        Align(
                          alignment: Alignment.centerLeft,
                          child: TextButton.icon(
                            onPressed:
                                _gravando ||
                                    _bloqueiosRegistrados.contains(
                                      item['memoriaId'],
                                    )
                                ? null
                                : () => _alterar(
                                    item['memoriaId'] as String,
                                    !_bloqueadas,
                                  ),
                            icon: Icon(
                              _bloqueadas
                                  ? Icons.lock_open_rounded
                                  : Icons.lock_outline,
                            ),
                            label: Text(
                              _bloqueiosRegistrados.contains(item['memoriaId'])
                                  ? 'Bloqueada nesta conversa'
                                  : _bloqueadas
                                  ? 'Desbloquear'
                                  : 'Bloquear',
                            ),
                          ),
                        ),
                    ],
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}
