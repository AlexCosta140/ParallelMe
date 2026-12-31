part of 'exportacoes_dados.dart';

const _tiposComplementares = {
  'perfil': _TipoRegistroExportado(
    'Perfil exportado',
    'Identificação da conta',
    {
      'sobrenome': 'Sobrenome',
      'email': 'E-mail',
      'emailConfirmado': 'E-mail confirmado',
      'dataNascimento': 'Nascimento',
      'dataCriacao': 'Criação da conta',
      'usuarioId': 'Identificador da conta',
      'fotoPerfilUrl': 'Referência da foto',
    },
    chaveTitulo: 'nome',
    chaveData: 'dataCriacao',
  ),
  'preferencias-conta': _TipoRegistroExportado(
    'Preferências exportadas da conta',
    'Preferências da conta',
    {
      'temaAplicativo': 'Tema',
      'idioma': 'Idioma',
      'fusoHorarioAutomatico': 'Fuso automático',
      'fusoHorarioId': 'Fuso escolhido',
      'formatoData': 'Formato da data',
      'formatoRelogio': 'Formato do relógio',
      'altoContraste': 'Alto contraste',
      'movimentoReduzido': 'Movimento reduzido',
      'escalaTexto': 'Escala de texto',
      'leitorTelaAprimorado': 'Leitor de tela aprimorado',
    },
  ),
  'preferencias-notificacoes': _TipoRegistroExportado(
    'Preferência exportada de notificação',
    'Preferência de notificação',
    {
      'canal': 'Canal',
      'habilitada': 'Habilitada',
      'alteradaEm': 'Última alteração',
    },
    chaveTitulo: 'tipo',
    chaveData: 'alteradaEm',
  ),
  'aceites': _TipoRegistroExportado(
    'Aceite exportado',
    'Aceite de documento',
    {
      'tipoPolitica': 'Tipo de política',
      'codigo': 'Código',
      'versao': 'Versão',
      'aceito': 'Aceito',
      'dataResposta': 'Data da resposta',
      'politicaPrivacidadeId': 'Identificador da política',
      'textoApresentadoHash': 'Hash do texto apresentado',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataResposta',
  ),
  'consentimentos': _TipoRegistroExportado(
    'Consentimento exportado',
    'Consentimento',
    {
      'codigo': 'Código',
      'statusConsentimento': 'Situação',
      'baseLegal': 'Base legal',
      'versaoAviso': 'Versão do aviso',
      'dataConcessao': 'Concessão',
      'dataRevogacao': 'Revogação',
      'dataExpiracao': 'Expiração',
      'revogavel': 'Pode ser revogado',
      'consentimentoId': 'Identificador do consentimento',
    },
    chaveTitulo: 'nome',
    chaveData: 'dataConcessao',
  ),
  'pagamentos': _TipoRegistroExportado(
    'Pagamento exportado',
    'Pagamento',
    {
      'statusTransacao': 'Situação',
      'valor': 'Valor',
      'moeda': 'Moeda',
      'dataCriacao': 'Criação',
      'dataConfirmacao': 'Confirmação',
      'transacaoId': 'Identificador da transação',
    },
    chaveTitulo: 'tipoOrigem',
    chaveData: 'dataCriacao',
  ),
  'solicitacoes': _TipoRegistroExportado(
    'Solicitação LGPD exportada',
    'Solicitação LGPD',
    {
      'protocolo': 'Protocolo',
      'statusSolicitacao': 'Situação',
      'escopoSolicitacao': 'Escopo',
      'identidadeVerificada': 'Identidade verificada',
      'dataRecebimento': 'Recebimento',
      'dataConclusao': 'Conclusão',
      'respostaTitular': 'Resposta ao titular',
      'motivoIndeferimento': 'Motivo do indeferimento',
      'perguntaComplemento': 'Complemento solicitado',
      'eventoComplementoId': 'Identificador do pedido de complemento',
      'solicitacaoPrivacidadeId': 'Identificador da solicitação',
    },
    chaveTitulo: 'tipoSolicitacao',
    chaveData: 'dataRecebimento',
    chaveTexto: 'descricaoSolicitacao',
    rotuloTexto: 'Descrição da solicitação',
  ),
  'assinatura': _TipoRegistroExportado(
    'Assinatura exportada',
    'Assinatura',
    {
      'codigoPlano': 'Código do plano',
      'status': 'Situação',
      'dataContratacao': 'Contratação',
      'dataInicioVigencia': 'Início da vigência',
      'dataFimPeriodoAtual': 'Fim do período',
      'dataFimToleranciaPagamento': 'Fim da tolerância de pagamento',
      'renovacaoAutomatica': 'Renovação automática',
      'cancelamentoAgendado': 'Cancelamento agendado',
      'dataCancelamentoEfetivo': 'Data efetiva do cancelamento',
      'assinaturaId': 'Identificador da assinatura',
    },
    chaveTitulo: 'nomePlano',
    chaveData: 'dataContratacao',
  ),
  'saldo': _TipoRegistroExportado(
    'Saldo exportado de créditos',
    'Saldo de créditos',
    {
      'inicioCiclo': 'Início do ciclo',
      'fimCiclo': 'Fim do ciclo',
      'creditosConcedidos': 'Concedidos no ciclo',
      'creditosMensaisRestantes': 'Restantes no ciclo',
      'creditosAdicionais': 'Adicionais',
      'cicloCreditoId': 'Identificador do ciclo',
    },
    chaveData: 'inicioCiclo',
  ),
  'consumo': _TipoRegistroExportado(
    'Consumo exportado de créditos',
    'Operação de consumo',
    {
      'status': 'Situação',
      'creditosReservados': 'Reservados',
      'creditosConsumidos': 'Consumidos',
      'dataInicio': 'Início',
      'dataConclusao': 'Conclusão',
      'operacaoId': 'Identificador da operação',
    },
    chaveData: 'dataInicio',
  ),
  'armazenamento': _TipoRegistroExportado(
    'Cota exportada de armazenamento',
    'Cota de armazenamento',
    {
      'inicioCiclo': 'Início do ciclo',
      'fimCiclo': 'Fim do ciclo',
      'cotaPlanoBytes': 'Cota do plano',
      'cotaAdicionalBytes': 'Cota adicional',
      'espacoUtilizadoBytes': 'Espaço utilizado',
      'espacoReservadoBytes': 'Espaço reservado',
    },
    chaveData: 'inicioCiclo',
  ),
  'itens-colecoes': _TipoRegistroExportado(
    'Item exportado da coleção',
    'Item da coleção',
    {
      'ordem': 'Posição',
      'adicionadoEm': 'Inclusão',
      'colecaoId': 'Identificador da coleção',
      'conteudoId': 'Identificador do conteúdo',
    },
    chaveTitulo: 'tipo',
    chaveData: 'adicionadoEm',
  ),
};

// As seções compostas usam os mesmos registros dos demais endpoints.
Iterable<(_TipoRegistroExportado?, Object?)> _registrosDaSecao(
  String secao,
  Object? dados,
  int pagina,
) sync* {
  const compostas = {
    'aceites-e-consentimentos': {
      'aceites': 'aceites',
      'consentimentos': 'consentimentos',
    },
    'assinatura': {'assinatura': 'assinatura'},
    'creditos': {'saldo': 'saldo', 'consumo': 'consumo'},
    'armazenamento': {'cota': 'armazenamento'},
  };
  final campos = compostas[secao];
  if (campos != null && dados is Dados) {
    for (final campo in dados.entries) {
      final tipo = _tiposExportados[campos[campo.key]];
      if (campo.key == 'saldo' && secao == 'creditos' && pagina > 1) continue;
      if (campo.value case final List itens) {
        for (final item in itens) {
          yield (tipo, item);
        }
      } else if (campo.value != null) {
        yield (tipo, campo.value);
      }
    }
  } else if (dados case final List itens) {
    for (final item in itens) {
      yield (_tiposExportados[secao], item);
    }
  } else if (dados != null) {
    yield (_tiposExportados[secao], dados);
  }
}

const _revisoesExportadas = {
  'historico-historias': ('historiaId', 'Comparar revisões da história'),
  'historico-memorias': ('memoriaId', 'Comparar revisões da memória'),
  'historico-bifurcacoes': ('bifurcacaoId', 'Comparar revisões da bifurcação'),
  'historico-alternativas': (
    'alternativaId',
    'Comparar revisões da alternativa',
  ),
};

class _ComparacaoExportada extends StatefulWidget {
  const _ComparacaoExportada({
    required this.api,
    required this.id,
    required this.titulo,
    required this.tipo,
    required this.registros,
  });

  final ParallelMeApi api;
  final String id;
  final String titulo;
  final _TipoRegistroExportado tipo;
  final List<Dados> registros;

  @override
  State<_ComparacaoExportada> createState() => _ComparacaoExportadaState();
}

class _ComparacaoExportadaState extends State<_ComparacaoExportada> {
  late Future<Dados> _autorizacao = _conferirExportacao(widget.api, widget.id);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.titulo)),
    body: Leitura(
      futuro: _autorizacao,
      recarregar: () => setState(
        () => _autorizacao = _conferirExportacao(widget.api, widget.id),
      ),
      montar: (_) {
        final a = widget.registros[0];
        final b = widget.registros[1];
        final tipo = widget.tipo;
        final campos = {
          if (tipo.chaveTitulo case final String chave) chave: 'Título',
          if (tipo.chaveTexto case final String chave) chave: tipo.rotuloTexto,
          ...tipo.campos,
        };
        return ColunaCentral(
          largura: 900,
          children: [
            for (final campo in campos.entries)
              if (a.containsKey(campo.key) || b.containsKey(campo.key))
                Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: PainelCosmos(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          campo.value,
                          style: Theme.of(context).textTheme.titleMedium,
                        ),
                        if (a[campo.key] == b[campo.key])
                          _CamposExportados(
                            valor: tipo.valorApresentado(
                              context,
                              campo.key,
                              a[campo.key],
                            ),
                          )
                        else
                          _CamposExportados(
                            valor: {
                              'Primeira revisão selecionada': tipo
                                  .valorApresentado(
                                    context,
                                    campo.key,
                                    a[campo.key],
                                  ),
                              'Segunda revisão selecionada': tipo
                                  .valorApresentado(
                                    context,
                                    campo.key,
                                    b[campo.key],
                                  ),
                            },
                          ),
                      ],
                    ),
                  ),
                ),
          ],
        );
      },
    ),
  );
}
