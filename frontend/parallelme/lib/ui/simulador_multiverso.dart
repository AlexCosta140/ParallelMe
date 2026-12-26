part of 'multiverso.dart';

class _SimuladorMultiversoTela extends StatelessWidget {
  const _SimuladorMultiversoTela({
    required this.api,
    required this.vidas,
    required this.podeCriar,
  });

  final ParallelMeApi api;
  final List<Dados> vidas;
  final bool podeCriar;

  Future<void> _imaginar(BuildContext context) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => SugestaoRealidadeTela(api: api)),
    );
    if (id != null && context.mounted) Navigator.of(context).pop(id);
  }

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Simulador Quântico')),
      body: ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.auto_awesome_outlined, color: ciano, size: 36),
                const SizedBox(height: 12),
                Text('E se eu…?', style: tema.headlineMedium),
                const SizedBox(height: 8),
                const Text(
                  'Imagine um novo ponto de partida ou compare caminhos '
                  'possíveis em uma realidade existente.',
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          if (podeCriar)
            FilledButton.icon(
              onPressed: () => _imaginar(context),
              icon: const Icon(Icons.auto_awesome_outlined),
              label: const Text('Imaginar uma nova realidade'),
            )
          else
            const Aviso('A criação de novas realidades está indisponível para esta conta.'),
          if (vidas.isNotEmpty) ...[
            const SizedBox(height: 20),
            Text('Explorar bifurcações', style: tema.titleLarge),
            const SizedBox(height: 8),
            for (final vida in vidas)
              Card(
                child: ListTile(
                  leading: Icon(iconeVida(vida['icone']), color: corVida(vida['cor'])),
                  title: Text(vida['nome'] as String),
                  subtitle: const Text('Consultar e comparar caminhos'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => BifurcacoesTela(
                        api: api,
                        vidaId: vida['vidaId'] as String,
                        vidaNome: vida['nome'] as String,
                        edita: vida['meuPapel'] == 1 || vida['meuPapel'] == 2,
                      ),
                    ),
                  ),
                ),
              ),
          ],
        ],
      ),
    );
  }
}
