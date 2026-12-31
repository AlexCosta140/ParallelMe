part of 'registros_vida.dart';

class _LeituraRegistroTela extends StatelessWidget {
  const _LeituraRegistroTela({required this.tipo, required this.item});

  final TipoRegistro tipo;
  final Dados item;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final classificacao = classificacoesNarrativas[item['classificacao']];
    return Scaffold(
      appBar: AppBar(title: const Text('Modo leitura')),
      body: ColunaCentral(
        largura: 720,
        children: [
          Text(
            tipo.nome,
            style: tema.textTheme.labelLarge?.copyWith(
              color: tema.colorScheme.primary,
            ),
          ),
          const SizedBox(height: 10),
          Text(item['titulo'] as String, style: tema.textTheme.headlineMedium),
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              Chip(
                label: Text(
                  item['visibilidade'] == 2 ? 'Privada' : 'Compartilhada',
                ),
              ),
              if (classificacao != null) Chip(label: Text(classificacao)),
              if (item['dataAcontecimento'] case final String data)
                Chip(label: Text(_dataCurta(context, DateTime.parse(data)))),
            ],
          ),
          const SizedBox(height: 12),
          SelectableText(
            item['conteudo'] as String,
            style: tema.textTheme.bodyLarge?.copyWith(height: 1.65),
          ),
        ],
      ),
    );
  }
}
