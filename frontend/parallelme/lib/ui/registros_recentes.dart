part of 'realidade.dart';

typedef _RegistroRecente = ({TipoRegistro tipo, Dados item, DateTime criado});

class _RegistrosRecentesTela extends StatefulWidget {
  const _RegistrosRecentesTela({
    required this.api,
    required this.rota,
    required this.vidaNome,
    required this.vidaId,
    required this.usuarioId,
    required this.edita,
    required this.inicio,
  });

  final ParallelMeApi api;
  final String rota;
  final String vidaNome;
  final String vidaId;
  final String usuarioId;
  final bool edita;
  final Dados inicio;

  @override
  State<_RegistrosRecentesTela> createState() => _RegistrosRecentesTelaState();
}

class _RegistrosRecentesTelaState extends State<_RegistrosRecentesTela> {
  late Future<List<_RegistroRecente>> _dados = _carregar();

  Future<List<_RegistroRecente>> _carregar() async {
    final grupos = await Future.wait(
      TipoRegistro.values.map((tipo) async {
        final itens = await widget.api.listar(
          '${widget.rota}/${tipo.rota}?pagina=1',
        );
        return [
          for (final item in itens.take(10))
            (
              tipo: tipo,
              item: item,
              criado: DateTime.parse(item['dataCriacao'] as String),
            ),
        ];
      }),
    );
    final registros = grupos.expand((grupo) => grupo).toList();
    registros.sort((a, b) {
      final porData = b.criado.compareTo(a.criado);
      if (porData != 0) return porData;
      final porTipo = a.tipo.index.compareTo(b.tipo.index);
      if (porTipo != 0) return porTipo;
      return (a.item[a.tipo.chave] as String).compareTo(
        b.item[b.tipo.chave] as String,
      );
    });
    return registros.take(10).toList();
  }

  void _atualizar() => setState(() => _dados = _carregar());

  Future<void> _abrir(_RegistroRecente registro) async {
    final tipo = registro.tipo;
    final id = Uri.encodeComponent(registro.item[tipo.chave] as String);
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => RegistroTela(
          api: widget.api,
          tipo: tipo,
          rota: '${widget.rota}/${tipo.rota}/$id',
          edita: widget.edita,
          usuarioId: widget.usuarioId,
          categorias: lista(widget.inicio[tipo.categoriasIniciais] ?? []),
        ),
      ),
    );
    if (alterou == true && mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Registros recentes'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar registros',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (registros) => ColunaCentral(
        largura: 760,
        children: [
          Text(
            widget.vidaNome,
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          const SizedBox(height: 14),
          if (widget.edita) ...[
            OutlinedButton.icon(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => PrepararConversaTela(
                    api: widget.api,
                    vidaId: widget.vidaId,
                    vidaNome: widget.vidaNome,
                    usuarioId: widget.usuarioId,
                  ),
                ),
              ),
              icon: const Icon(Icons.forum_outlined),
              label: const Text('Preparar conversa'),
            ),
            const SizedBox(height: 12),
          ],
          if (registros.isEmpty)
            const Aviso('Ainda não há histórias ou memórias para mostrar.'),
          for (final registro in registros)
            Padding(
              padding: const EdgeInsets.only(bottom: 8),
              child: Card(
                child: ListTile(
                  leading: Icon(registro.tipo.icone, color: ciano),
                  title: Text(registro.item['titulo'] as String),
                  subtitle: Text(
                    '${registro.tipo.nome} · ${horarioFormatado(context, registro.item['dataCriacao'] as String)}',
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _abrir(registro),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
