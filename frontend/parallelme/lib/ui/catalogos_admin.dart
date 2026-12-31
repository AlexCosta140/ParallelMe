part of 'administracao.dart';

const _categoriasSistema = 'api/admin/vidas/categorias';
const _gerirCategoriasSistema = 'VIDAS.GERIR_CATEGORIAS_PADRAO';
const _categoriasAjudaAdmin = 'api/admin/suporte/categorias';
const _metasChamados = 'api/admin/suporte/metas-atendimento';
const _complexidadeAdmin =
    'api/admin/sistema/configuracoes-operacionais/complexidade-senha';
const _camposCategoriaAjuda = {
  'codigo': 'Código',
  'descricao': 'Descrição',
  'ativa': 'Ativa',
  'ordemExibicao': 'Ordem de exibição',
};

const _consultasCatalogos = {
  'categorias-padrao-admin': _ConsultaOperacional(
    'Categorias padrão das realidades',
    _categoriasSistema,
    _FormatoConsulta.paginada,
    {
      'descricao': 'Descrição',
      'ativa': 'Ativa',
      'ordemExibicao': 'Ordem',
      'icone': 'Ícone',
      'cor': 'Cor',
    },
    campoTitulo: 'nome',
    identificador: 'categoriaVidaId',
  ),
  'categorias-ajuda-admin': _ConsultaOperacional(
    'Categorias da Central de Ajuda',
    _categoriasAjudaAdmin,
    _FormatoConsulta.paginada,
    _camposCategoriaAjuda,
    campoTitulo: 'nome',
    identificador: 'categoriaId',
    destinos: ['categoria-ajuda-admin'],
  ),
  'categoria-ajuda-admin': _ConsultaOperacional(
    'Detalhe da categoria de ajuda',
    '$_categoriasAjudaAdmin/{id}',
    _FormatoConsulta.detalhe,
    _camposCategoriaAjuda,
    campoTitulo: 'nome',
    destinos: ['impacto-categoria-ajuda'],
    projetar: _editarCategoriaAjuda,
  ),
  'impacto-categoria-ajuda': _ConsultaOperacional(
    'Impacto editorial da categoria',
    '$_categoriasAjudaAdmin/{id}/impacto',
    _FormatoConsulta.detalhe,
    {
      'categoriaId': 'Categoria',
      'artigosPublicados': 'Artigos publicados',
      'chamadosEmAberto': 'Chamados em aberto',
    },
  ),
  'prazo-do-chamado': _ConsultaOperacional(
    'Prazos deste chamado',
    '$_chamadosOperacao/{id}/prazo',
    _FormatoConsulta.detalhe,
    {
      'numeroProtocolo': 'Protocolo',
      'status': 'Situação',
      'criadoEm': 'Abertura',
      'respostaAte': 'Responder até',
      'resolucaoAte': 'Resolver até',
      'respondidoEm': 'Respondido em',
      'resolvidoEm': 'Resolvido em',
      'respostaVencida': 'Resposta vencida',
      'resolucaoVencida': 'Resolução vencida',
    },
  ),
  'etiquetas-do-chamado': _ConsultaOperacional(
    'Etiquetas deste chamado',
    '$_chamadosOperacao/{id}/etiquetas',
    _FormatoConsulta.paginada,
    {'etiquetaId': 'Identificador', 'descricao': 'Descrição', 'ativa': 'Ativa'},
    campoTitulo: 'nome',
  ),
  'complexidade-admin': _ConsultaOperacional(
    'Regras de complexidade de senha',
    _complexidadeAdmin,
    _FormatoConsulta.lista,
    {'valor': 'Valor', 'ativo': 'Ativo', 'editavel': 'Editável na API'},
    campoTitulo: 'chave',
  ),
  'complexidade-admin-historico': _ConsultaOperacional(
    'Histórico da complexidade de senha',
    '$_complexidadeAdmin/historico',
    _FormatoConsulta.paginada,
    {
      'operadorId': 'Operador',
      'dataCriacao': 'Data',
      'dadosAnteriores': 'Antes',
      'dadosNovos': 'Depois',
    },
    campoTitulo: 'motivo',
  ),
};

Dados _editarCategoriaAjuda(Dados dado) => {
  ...dado,
  'ordem': dado['ordemExibicao'],
};

const _acoesCatalogos = [
  _AcaoGestao(
    'lista-categorias-padrao-admin',
    'Criar categoria padrão',
    'POST',
    _categoriasSistema,
    _gerirCategoriasSistema,
    campos: [_nome120, _descricao500, _ordem],
  ),
  _AcaoGestao(
    'categorias-padrao-admin',
    'Editar categoria padrão',
    'PUT',
    '$_categoriasSistema/{id}',
    _gerirCategoriasSistema,
    versao: 'versaoGestao',
    campos: [
      _CampoGestao('dados.nome', 'Nome', max: 120),
      _CampoGestao('dados.descricao', 'Descrição', max: 500, opcional: true),
      _CampoGestao(
        'dados.ordemExibicao',
        'Ordem de exibição',
        tipo: _TipoCampo.inteiro,
        minimo: 0,
        maximo: 32767,
      ),
      _CampoGestao('dados.icone', 'Ícone', max: 40, opcional: true),
      _CampoGestao(
        'dados.cor',
        'Cor hexadecimal',
        max: 7,
        formato: r'^#[0-9a-fA-F]{6}$',
        opcional: true,
      ),
    ],
  ),
  _AcaoGestao(
    'categorias-padrao-admin',
    'Alterar disponibilidade da categoria padrão',
    'PUT',
    '$_categoriasSistema/{id}/ativacao',
    _gerirCategoriasSistema,
    versao: 'versaoGestao',
    campos: [_ativa],
  ),
  _AcaoGestao(
    'lista-categorias-ajuda-admin',
    'Criar categoria da Central de Ajuda',
    'POST',
    _categoriasAjudaAdmin,
    _editorialGestao,
    campos: [
      _CampoGestao('codigo', 'Código', max: 40, formato: r'^[A-Z0-9_]+$'),
      _nome120,
      _CampoGestao('descricao', 'Descrição', max: 400, opcional: true),
      _CampoGestao(
        'ordem',
        'Ordem',
        tipo: _TipoCampo.inteiro,
        minimo: 0,
        maximo: 32767,
        padrao: 0,
      ),
    ],
  ),
  _AcaoGestao(
    'categoria-ajuda-admin',
    'Editar categoria da Central de Ajuda',
    'PUT',
    '$_categoriasAjudaAdmin/{id}',
    _editorialGestao,
    versao: 'versaoRegistro',
    campos: [
      _nome120,
      _CampoGestao('descricao', 'Descrição', max: 400, opcional: true),
      _CampoGestao(
        'ordem',
        'Ordem',
        tipo: _TipoCampo.inteiro,
        minimo: 0,
        maximo: 32767,
      ),
      _ativa,
    ],
  ),
  _AcaoGestao(
    'meta',
    'Definir prazos de atendimento',
    'PUT',
    '$_metasChamados/{id}',
    _filaGestao,
    versao: 'versao',
    campos: [
      _CampoGestao(
        'minutosResposta',
        'Prazo de resposta em minutos',
        tipo: _TipoCampo.inteiro,
        minimo: 1,
        maximo: 43200,
      ),
      _CampoGestao(
        'minutosResolucao',
        'Prazo de resolução em minutos',
        tipo: _TipoCampo.inteiro,
        minimo: 1,
        maximo: 43200,
      ),
    ],
  ),
  _AcaoGestao(
    'meta',
    'Desativar prazo da categoria',
    'DELETE',
    '$_metasChamados/{id}',
    _filaGestao,
    versao: 'versao',
    campoEstado: 'ativa',
    estadoExigido: true,
  ),
  _AcaoGestao(
    'lista-etiquetas-do-chamado',
    'Vincular etiqueta ao chamado',
    'PUT',
    '$_chamadosOperacao/{id}/etiquetas/{alvo}',
    _atenderChamados,
    campos: [
      _CampoGestao('@alvo', 'Identificador da etiqueta', tipo: _TipoCampo.uuid),
    ],
  ),
  _AcaoGestao(
    'etiquetas-do-chamado',
    'Remover etiqueta do chamado',
    'DELETE',
    '$_chamadosOperacao/{id}/etiquetas/{etiquetaId}',
    _atenderChamados,
    segmentosDoItem: {'{etiquetaId}': 'etiquetaId'},
  ),
];
