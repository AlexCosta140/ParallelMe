import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

part 'leitura_memoria_conversa.dart';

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

  void _abrirRegistro(Dados memoria) => Navigator.of(context).push<void>(
    MaterialPageRoute(
      builder: (_) => _DetalheMemoriaConversa(
        item: memoria,
        tipo: _TipoMemoriaConversa.consultada,
        gerenciar: _abrir,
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
              onPressed: () => _abrirRegistro(memoria),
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

  Future<void> _alterar(Dados item, bool bloquear) async {
    if (_gravando || !widget.edita) return;
    final id = item['memoriaId'] as String;
    final acao = bloquear ? 'Bloquear memória' : 'Desbloquear memória';
    final confirmou = await revisarAcao(
      context,
      titulo: acao,
      item: (item['titulo'] ?? item['tituloMemoriaUtilizada']) as String,
      efeito: bloquear
          ? 'Esta memória ficará fora do contexto das próximas respostas desta conversa.'
          : 'Esta memória voltará a ficar disponível para as próximas respostas desta conversa.',
      confirmar: acao,
      icone: bloquear ? Icons.lock_outline_rounded : Icons.lock_open_rounded,
      dados: [
        if (item['versaoMemoriaUtilizada'] case final int versao)
          ('Versão consultada nesta resposta', '$versao'),
        if (item['dataExclusao'] case final String data)
          ('Bloqueada em', horarioFormatado(context, data)),
      ],
    );
    if (!confirmou || !mounted || _gravando) return;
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

  void _abrirOriginal(Dados item) {
    final id = item['memoriaId'] as String;
    final segmentos = Uri.parse(widget.rota).pathSegments;
    final rota = Uri(
      pathSegments: [...segmentos.take(3), 'memorias', id],
    ).toString();
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _LeituraMemoriaConversaTela(api: widget.api, rota: rota),
      ),
    );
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
                            color: Theme.of(context)
                                .colorScheme
                                .onSurfaceVariant,
                          ),
                        ),
                      Align(
                        alignment: Alignment.centerLeft,
                        child: TextButton.icon(
                          icon: const Icon(Icons.chevron_right_rounded),
                          label: const Text('Consultar detalhes'),
                          onPressed: () => Navigator.of(context).push<void>(
                            MaterialPageRoute(
                              builder: (_) => _DetalheMemoriaConversa(
                                item: item,
                                abrirOriginal: rastreando ? null : () => _abrirOriginal(item),
                                tipo: rastreando
                                    ? _TipoMemoriaConversa.consultada
                                    : _bloqueadas
                                    ? _TipoMemoriaConversa.bloqueada
                                    : _TipoMemoriaConversa.disponivel,
                              ),
                            ),
                          ),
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
                                    item,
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

enum _TipoMemoriaConversa {
  consultada('Memória usada na resposta', Icons.psychology_alt_outlined),
  disponivel('Memória disponível', Icons.library_books_outlined),
  bloqueada('Memória bloqueada', Icons.lock_outline_rounded);

  const _TipoMemoriaConversa(this.titulo, this.icone);
  final String titulo;
  final IconData icone;
}

class _DetalheMemoriaConversa extends StatelessWidget {
  const _DetalheMemoriaConversa({
    required this.item,
    required this.tipo,
    this.gerenciar,
    this.abrirOriginal,
  });
  final Dados item;
  final _TipoMemoriaConversa tipo;
  final VoidCallback? gerenciar;
  final VoidCallback? abrirOriginal;

  @override
  Widget build(BuildContext context) {
    final consultada = tipo == _TipoMemoriaConversa.consultada;
    final titulo =
        item[consultada ? 'tituloMemoriaUtilizada' : 'titulo'] as String;
    return Scaffold(
      appBar: AppBar(title: Text(tipo.titulo)),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(tipo.icone, color: ciano),
                const SizedBox(height: 10),
                Text(titulo, style: Theme.of(context).textTheme.titleLarge),
                const SizedBox(height: 10),
                ...switch (tipo) {
                  _TipoMemoriaConversa.consultada => [
                    if (item['versaoMemoriaUtilizada'] case final int versao)
                      Text('Versão consultada $versao')
                    else
                      const Text('Versão não registrada'),
                    if (item['dataUtilizacao'] case final String data)
                      Text('Consultada em ${horarioFormatado(context, data)}'),
                    const SizedBox(height: 8),
                    const Text(
                      'Este é o registro de uso da memória nesta resposta.',
                    ),
                  ],
                  _TipoMemoriaConversa.disponivel => [
                    if (item['importancia'] case final int importancia)
                      Text(
                        'Importância: ${const {1: 'Baixa', 2: 'Média', 3: 'Alta'}[importancia] ?? 'Indisponível'}',
                      ),
                    const SizedBox(height: 8),
                    const Text(
                      'Esta memória pode ser consultada ao gerar novas respostas.',
                    ),
                  ],
                  _TipoMemoriaConversa.bloqueada => [
                    if (item['dataExclusao'] case final String data)
                      Text('Bloqueada em ${horarioFormatado(context, data)}'),
                    const SizedBox(height: 8),
                    const Text(
                      'Esta memória foi excluída do contexto das próximas respostas desta conversa.',
                    ),
                  ],
                },
              ],
            ),
          ),
          if (abrirOriginal case final VoidCallback abrir) ...[
            const SizedBox(height: 12),
            OutlinedButton.icon(
              onPressed: abrir,
              icon: const Icon(Icons.menu_book_outlined),
              label: const Text('Ler memória atual'),
            ),
          ],
          if (gerenciar case final VoidCallback abrir)
            TextButton(
              onPressed: abrir,
              child: const Text('Ver todas as memórias da resposta'),
            ),
        ],
      ),
    );
  }
}
