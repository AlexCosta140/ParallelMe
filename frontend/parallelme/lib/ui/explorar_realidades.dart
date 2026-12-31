part of 'multiverso.dart';

enum _VinculoRealidade {
  todas('Todas'),
  proprias('Próprias'),
  compartilhadas('Compartilhadas');

  const _VinculoRealidade(this.rotulo);
  final String rotulo;
}

class _ExplorarRealidadesTela extends StatefulWidget {
  const _ExplorarRealidadesTela({required this.api, required this.abrir});

  final ParallelMeApi api;
  final Future<void> Function(Dados) abrir;

  @override
  State<_ExplorarRealidadesTela> createState() => _ExplorarRealidadesTelaState();
}

class _ExplorarRealidadesTelaState extends State<_ExplorarRealidadesTela> {
  _VinculoRealidade _vinculo = _VinculoRealidade.todas;
  String _nome = '';
  bool _incluirInativas = false;
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() => widget.api.obter(
    'api/vidas?incluirInativas=$_incluirInativas',
  );

  void _atualizar() => setState(() => _dados = _carregar());

  bool _corresponde(Dados vida) {
    final propria = vida['souProprietario'] == true;
    final vinculoConfere = switch (_vinculo) {
      _VinculoRealidade.todas => true,
      _VinculoRealidade.proprias => propria,
      _VinculoRealidade.compartilhadas => !propria,
    };
    return vinculoConfere &&
        (vida['nome'] as String).toLowerCase().contains(_nome);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Explorar realidades'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar realidades',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final realidades = lista(dados['vidas']).where(_corresponde);
        return ColunaCentral(
          largura: 820,
          children: [
            TextFormField(
              initialValue: _nome,
              onChanged: (valor) => setState(() => _nome = valor.trim().toLowerCase()),
              decoration: const InputDecoration(
                labelText: 'Nome da realidade',
                prefixIcon: Icon(Icons.search_rounded),
              ),
            ),
            const SizedBox(height: 12),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final vinculo in _VinculoRealidade.values)
                  ChoiceChip(
                    label: Text(vinculo.rotulo),
                    selected: _vinculo == vinculo,
                    onSelected: (valor) {
                      if (valor) setState(() => _vinculo = vinculo);
                    },
                  ),
                FilterChip(
                  label: const Text('Incluir inativas'),
                  selected: _incluirInativas,
                  onSelected: (valor) => setState(() {
                    _incluirInativas = valor;
                    _dados = _carregar();
                  }),
                ),
              ],
            ),
            const SizedBox(height: 12),
            if (realidades.isEmpty)
              const Aviso('Nenhuma realidade encontrada com estes filtros.'),
            for (final vida in realidades)
              Card(
                child: ListTile(
                  leading: Icon(iconeVida(vida['icone']), color: corVida(vida['cor'])),
                  title: Text(vida['nome'] as String),
                  subtitle: Text([
                    vida['souProprietario'] == true ? 'Própria' : 'Compartilhada',
                    if (vida['statusVida'] != 1) 'Inativa',
                  ].join(' · ')),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () async {
                    await widget.abrir(vida);
                    if (mounted) _atualizar();
                  },
                ),
              ),
          ],
        );
      },
    ),
  );
}
