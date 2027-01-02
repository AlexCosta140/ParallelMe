part of 'arquivos_realidade.dart';

const _semCategoriaHistoria = 'sem-categoria';

class _FiltrosGaleria extends StatelessWidget {
  const _FiltrosGaleria({
    required this.formato,
    required this.categorias,
    required this.categoriaHistoria,
    required this.periodo,
    required this.nome,
    required this.filtrarPeriodo,
    required this.limpar,
    required this.trocarFormato,
    required this.trocarCategoria,
    required this.removerPeriodo,
    required this.removerNome,
  });

  final _CategoriaAcervo formato;
  final Future<List<Dados>>? categorias;
  final String categoriaHistoria;
  final DateTimeRange? periodo;
  final String nome;
  final VoidCallback filtrarPeriodo;
  final VoidCallback? limpar;
  final ValueChanged<_CategoriaAcervo> trocarFormato;
  final ValueChanged<String> trocarCategoria;
  final VoidCallback removerPeriodo;
  final VoidCallback removerNome;

  Widget _categorias() => FutureBuilder<List<Dados>>(
    future: categorias,
    builder: (context, estado) {
      if (estado.hasError) {
        return const Text('Categorias indisponíveis. Atualize os arquivos.');
      }
      final opcoes = <String, String>{
        '': 'Todas as categorias',
        for (final categoria in estado.data ?? const <Dados>[])
          categoria['categoriaHistoriaId'] as String? ?? _semCategoriaHistoria:
              categoria['nome'] as String? ?? 'Sem categoria',
      };
      if (!opcoes.containsKey(categoriaHistoria)) {
        opcoes[categoriaHistoria] = 'Categoria selecionada';
      }
      return DropdownButtonFormField<String>(
        key: ValueKey(categoriaHistoria),
        initialValue: categoriaHistoria,
        isExpanded: true,
        decoration: const InputDecoration(labelText: 'Categoria da história'),
        items: [
          for (final opcao in opcoes.entries)
            DropdownMenuItem(
              value: opcao.key,
              child: Text(opcao.value, overflow: TextOverflow.ellipsis),
            ),
        ],
        onChanged: estado.connectionState != ConnectionState.done
            ? null
            : (opcao) {
                if (opcao != null) trocarCategoria(opcao);
              },
      );
    },
  );

  @override
  Widget build(BuildContext context) => PainelCosmos(
    child: Wrap(
      crossAxisAlignment: WrapCrossAlignment.center,
      spacing: 12,
      runSpacing: 12,
      children: [
        SizedBox(
          width: 216,
          child: DropdownButtonFormField<_CategoriaAcervo>(
            key: ValueKey(formato),
            initialValue: formato,
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Formato'),
            items: [
              for (final item in _CategoriaAcervo.values)
                DropdownMenuItem(value: item, child: Text(item.rotulo)),
            ],
            onChanged: (novo) {
              if (novo != null) trocarFormato(novo);
            },
          ),
        ),
        if (categorias != null) SizedBox(width: 250, child: _categorias()),
        OutlinedButton.icon(
          onPressed: filtrarPeriodo,
          icon: const Icon(Icons.date_range_outlined),
          label: const Text('Período de envio'),
        ),
        if (periodo case final DateTimeRange selecionado)
          InputChip(
            label: Text(_rotuloPeriodoArquivos(context, selecionado)),
            deleteButtonTooltipMessage: 'Limpar filtro de data',
            onDeleted: removerPeriodo,
          ),
        if (nome.isNotEmpty)
          InputChip(
            label: Text(nome, maxLines: 1, overflow: TextOverflow.ellipsis),
            deleteButtonTooltipMessage: 'Limpar filtro de nome',
            onDeleted: removerNome,
          ),
        if (limpar != null)
          TextButton(onPressed: limpar, child: const Text('Limpar filtros')),
      ],
    ),
  );
}

class _GaleriaArquivos extends StatelessWidget {
  const _GaleriaArquivos({
    required this.arquivos,
    required this.grade,
    required this.mostrarHistoria,
    required this.abrir,
  });

  final List<Dados> arquivos;
  final bool grade;
  final bool mostrarHistoria;
  final ValueChanged<Dados> abrir;

  IconData _icone(Dados arquivo) =>
      switch ((arquivo['tipoMime'] as String).split('/').first) {
        'image' => Icons.image_outlined,
        'audio' => Icons.headphones_outlined,
        'video' => Icons.movie_outlined,
        _ => Icons.picture_as_pdf_outlined,
      };

  String _resumo(BuildContext context, Dados arquivo) {
    final data = arquivo['dataUpload'] as String?;
    final instante = data == null ? null : DateTime.tryParse(data);
    final utc = instante == null || instante.isUtc
        ? instante
        : DateTime.tryParse('${data}Z');
    final dia = utc == null
        ? null
        : MaterialLocalizations.of(context).formatCompactDate(utc.toLocal());
    return [
      if (mostrarHistoria) arquivo['historia'] as String,
      if (arquivo['nomeCategoriaHistoria'] case final String categoria)
        categoria,
      if (arquivo['capa'] == true) 'Capa',
      if (dia != null) dia,
      formatarBytes(arquivo['tamanhoBytes'] as num),
    ].join(' · ');
  }

  @override
  Widget build(BuildContext context) {
    if (!grade) {
      return Column(
        children: [
          for (final arquivo in arquivos)
            Card(
              child: ListTile(
                leading: Icon(_icone(arquivo), color: ciano),
                title: Text(arquivo['nomeOriginal'] as String),
                subtitle: Text(_resumo(context, arquivo)),
                onTap: () => abrir(arquivo),
              ),
            ),
        ],
      );
    }

    return GridView.builder(
      shrinkWrap: true,
      physics: const NeverScrollableScrollPhysics(),
      gridDelegate: SliverGridDelegateWithMaxCrossAxisExtent(
        maxCrossAxisExtent: 245,
        mainAxisExtent:
            150 +
            (MediaQuery.textScalerOf(context).scale(16) - 16).clamp(0, 64) * 4,
        mainAxisSpacing: 8,
        crossAxisSpacing: 8,
      ),
      itemCount: arquivos.length,
      itemBuilder: (context, indice) {
        final arquivo = arquivos[indice];
        return Card(
          clipBehavior: Clip.antiAlias,
          child: InkWell(
            onTap: () => abrir(arquivo),
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Icon(_icone(arquivo), color: ciano, size: 28),
                  const SizedBox(height: 8),
                  Text(
                    arquivo['nomeOriginal'] as String,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: Theme.of(context).textTheme.titleSmall,
                  ),
                  const SizedBox(height: 4),
                  Expanded(
                    child: Text(
                      _resumo(context, arquivo),
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ),
                ],
              ),
            ),
          ),
        );
      },
    );
  }
}
