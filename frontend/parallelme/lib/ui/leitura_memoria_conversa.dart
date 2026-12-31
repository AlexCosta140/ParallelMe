part of 'conversa_memorias.dart';

class _LeituraMemoriaConversaTela extends StatefulWidget {
  const _LeituraMemoriaConversaTela({required this.api, required this.rota});

  final ParallelMeApi api;
  final String rota;

  @override
  State<_LeituraMemoriaConversaTela> createState() =>
      _LeituraMemoriaConversaTelaState();
}

class _LeituraMemoriaConversaTelaState
    extends State<_LeituraMemoriaConversaTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text('Ler memória atual')),
      body: Leitura(
        futuro: _dados,
        recarregar: () =>
            setState(() => _dados = widget.api.obter(widget.rota)),
        montar: (item) => ColunaCentral(
          largura: 720,
          children: [
            Text(item['titulo'] as String, style: tema.textTheme.headlineSmall),
            const SizedBox(height: 10),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                Chip(
                  label: Text(
                    item['visibilidade'] == 2 ? 'Privada' : 'Compartilhada',
                  ),
                ),
                if (const {
                      1: 'Baixa',
                      2: 'Média',
                      3: 'Alta',
                    }[item['importancia']]
                    case final String importancia)
                  Chip(label: Text('Importância: $importancia')),
                if (classificacoesNarrativas[item['classificacao']]
                    case final String tipo)
                  Chip(label: Text(tipo)),
              ],
            ),
            const SizedBox(height: 10),
            if ((item['dataAlteracao'] ?? item['dataCriacao'])
                case final String data)
              Text(horarioFormatado(context, data)),
            const SizedBox(height: 12),
            SelectableText(
              item['conteudo'] as String,
              style: tema.textTheme.bodyLarge?.copyWith(height: 1.65),
            ),
          ],
        ),
      ),
    );
  }
}
