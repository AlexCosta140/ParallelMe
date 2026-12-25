import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:qr_flutter/qr_flutter.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

const _rota = 'api/autenticacao/dois-fatores';
const _eventos = {
  'TOTP_ATIVADO': 'Autenticador ativado',
  'TOTP_DESATIVADO': 'Autenticador desativado',
  'TOTP_CODIGOS_REGERADOS': 'Novos códigos de recuperação gerados',
};

String _erroTotp(Object erro) =>
    erro is ApiFalha && erro.codigo == 'AUTENTICACAO_INVALIDA'
    ? 'Não foi possível validar suas credenciais. Confira a senha e o código informado.'
    : erroVisivel(erro);

class DoisFatoresTela extends StatefulWidget {
  const DoisFatoresTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<DoisFatoresTela> createState() => _DoisFatoresTelaState();
}

class _DoisFatoresTelaState extends State<DoisFatoresTela> {
  late Future<Dados> _dados = _carregar();
  bool _ocupada = false;
  String? _erro;

  Future<Dados> _carregar() async {
    final estado = await widget.api.obter(_rota);
    if (estado['ativo'] == true) {
      final codigos = await widget.api.obter('$_rota/codigos-recuperacao');
      return {...estado, 'disponiveis': codigos['disponiveis']};
    }
    try {
      return {...estado, 'pendente': await widget.api.obter('$_rota/cadastro')};
    } on ApiFalha catch (erro) {
      if (erro.status != 404) rethrow;
      return estado;
    }
  }

  void _recarregar() => setState(() {
    _dados = _carregar();
    _erro = null;
  });

  Future<void> _abrirCadastro(Dados cadastro) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) =>
            _ConfirmarAutenticadorTela(api: widget.api, cadastro: cadastro),
      ),
    );
    if (mounted) _recarregar();
  }

  Future<void> _iniciar(bool substituir) async {
    if (_ocupada) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar configuração do autenticador',
      item: 'Autenticação em dois fatores',
      efeito: substituir
          ? 'A chave pendente será substituída pela nova configuração.'
          : 'Será gerada uma chave para cadastrar no aplicativo autenticador.',
      confirmar: 'Continuar configuração',
      icone: Icons.security_outlined,
    );
    if (!confirmou || !mounted || _ocupada) return;
    final prova = await _pedirProva(
      context,
      titulo: substituir ? 'Gerar nova chave' : 'Ativar autenticador',
      acao: 'Gerar chave',
      mensagem: substituir
          ? 'A configuração pendente anterior será substituída.'
          : null,
    );
    if (prova == null || !mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      final cadastro = objeto(
        await widget.api.gravar('POST', '$_rota/cadastro', prova),
      );
      if (mounted) await _abrirCadastro(cadastro);
    } catch (erro) {
      if (mounted) setState(() => _erro = _erroTotp(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  Future<void> _alterarAtivo({required bool desativar}) async {
    if (_ocupada) return;
    final confirmou = await revisarAcao(
      context,
      titulo: desativar
          ? 'Revisar desativação do autenticador'
          : 'Revisar novos códigos de recuperação',
      item: 'Autenticação em dois fatores',
      efeito: desativar
          ? 'Os códigos de recuperação perderão a validade. Outros dispositivos precisarão entrar novamente.'
          : 'Os códigos de recuperação existentes perderão a validade.',
      confirmar: desativar
          ? 'Continuar para desativar'
          : 'Continuar para gerar códigos',
      icone: Icons.security_outlined,
    );
    if (!confirmou || !mounted || _ocupada) return;
    final prova = await _pedirProva(
      context,
      titulo: desativar ? 'Desativar autenticador' : 'Gerar novos códigos',
      acao: desativar ? 'Desativar' : 'Gerar códigos',
      mensagem: desativar
          ? 'Seus códigos de recuperação serão revogados e os outros dispositivos precisarão entrar de novo.'
          : 'Os códigos de recuperação que você guardou serão substituídos.',
      exigeCodigo: true,
      aceitaRecuperacao: desativar,
    );
    if (prova == null || !mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      final resultado = await widget.api.gravar(
        'POST',
        '$_rota/${desativar ? 'desativacao' : 'codigos-recuperacao'}',
        prova,
      );
      if (!mounted) return;
      if (!desativar) await _mostrarCodigos(context, resultado);
      if (mounted) _recarregar();
    } catch (erro) {
      if (mounted) setState(() => _erro = _erroTotp(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  Future<void> _cancelar(Dados pendente) async {
    if (_ocupada) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar cancelamento da configuração',
      item: 'Autenticador pendente',
      efeito: 'A chave pendente deixará de poder ser confirmada.',
      confirmar: 'Continuar para cancelar',
      icone: Icons.cancel_outlined,
    );
    if (!confirmou || !mounted || _ocupada) return;
    final prova = await _pedirProva(
      context,
      titulo: 'Cancelar configuração',
      acao: 'Cancelar configuração',
      mensagem: 'A chave pendente deixará de poder ser confirmada.',
    );
    if (prova == null || !mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.gravar(
        'POST',
        '$_rota/cadastro/${pendente['id']}/cancelamento',
        prova,
      );
      if (mounted) _recarregar();
    } catch (erro) {
      if (mounted) setState(() => _erro = _erroTotp(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupada,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Autenticação em duas etapas'),
        actions: [
          IconButton(
            tooltip: 'Atualizar',
            onPressed: _ocupada ? null : _recarregar,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: Leitura(
        futuro: _dados,
        recarregar: _recarregar,
        montar: (dados) {
          final ativo = dados['ativo'] == true;
          final pendente = dados['pendente'] as Dados?;
          final tema = Theme.of(context);
          return ColunaCentral(
            largura: 700,
            children: [
              PainelCosmos(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Icon(
                      ativo
                          ? Icons.verified_user_outlined
                          : Icons.security_rounded,
                      color: tema.colorScheme.primary,
                      size: 36,
                    ),
                    const SizedBox(height: 12),
                    Text(
                      ativo ? 'Autenticador ativo' : 'Autenticador desativado',
                      style: tema.textTheme.titleLarge,
                    ),
                    const SizedBox(height: 8),
                    if (ativo) ...[
                      if (dados['confirmadoEm'] case final String data)
                        Text('Ativado em ${horarioFormatado(context, data)}'),
                      Text(
                        'Códigos de recuperação disponíveis · ${dados['disponiveis']}',
                      ),
                    ] else
                      const Text(
                        'Use um código do aplicativo autenticador após informar sua senha no login.',
                      ),
                  ],
                ),
              ),
              const SizedBox(height: 14),
              if (_erro != null) ...[
                Aviso(_erro!, erro: true),
                const SizedBox(height: 10),
              ],
              if (_ocupada) ...[
                const LinearProgressIndicator(),
                const SizedBox(height: 10),
              ],
              if (ativo) ...[
                FilledButton(
                  onPressed: _ocupada
                      ? null
                      : () => _alterarAtivo(desativar: false),
                  child: const Text('Gerar novos códigos de recuperação'),
                ),
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: _ocupada
                      ? null
                      : () => _alterarAtivo(desativar: true),
                  child: const Text('Desativar autenticador'),
                ),
              ] else if (pendente != null) ...[
                Aviso(
                  'Configuração pendente até ${horarioFormatado(context, pendente['expiraEm'] as String)}.',
                ),
                const SizedBox(height: 10),
                FilledButton(
                  onPressed: _ocupada ? null : () => _abrirCadastro(pendente),
                  child: const Text('Confirmar configuração'),
                ),
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: _ocupada ? null : () => _iniciar(true),
                  child: const Text('Gerar nova chave'),
                ),
                TextButton(
                  onPressed: _ocupada ? null : () => _cancelar(pendente),
                  child: const Text('Cancelar configuração'),
                ),
              ] else
                FilledButton(
                  onPressed: _ocupada ? null : () => _iniciar(false),
                  child: const Text('Ativar aplicativo autenticador'),
                ),
              const SizedBox(height: 14),
              Card(
                child: ListTile(
                  leading: Icon(
                    Icons.history_rounded,
                    color: tema.colorScheme.secondary,
                  ),
                  title: const Text('Histórico do autenticador'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: _ocupada
                      ? null
                      : () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) =>
                                _HistoricoAutenticadorTela(api: widget.api),
                          ),
                        ),
                ),
              ),
            ],
          );
        },
      ),
    ),
  );
}

Future<Dados?> _pedirProva(
  BuildContext context, {
  required String titulo,
  required String acao,
  String? mensagem,
  bool exigeCodigo = false,
  bool aceitaRecuperacao = false,
}) => showDialog<Dados>(
  context: context,
  builder: (_) => _ProvaAutenticador(
    titulo: titulo,
    acao: acao,
    mensagem: mensagem,
    exigeCodigo: exigeCodigo,
    aceitaRecuperacao: aceitaRecuperacao,
  ),
);

class _ProvaAutenticador extends StatefulWidget {
  const _ProvaAutenticador({
    required this.titulo,
    required this.acao,
    this.mensagem,
    required this.exigeCodigo,
    required this.aceitaRecuperacao,
  });
  final String titulo;
  final String acao;
  final String? mensagem;
  final bool exigeCodigo;
  final bool aceitaRecuperacao;

  @override
  State<_ProvaAutenticador> createState() => _ProvaAutenticadorState();
}

class _ProvaAutenticadorState extends State<_ProvaAutenticador> {
  final _form = GlobalKey<FormState>();
  final _senha = TextEditingController();
  final _codigo = TextEditingController();

  @override
  void dispose() {
    _senha.dispose();
    _codigo.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
    title: Text(widget.titulo),
    content: SingleChildScrollView(
      child: Form(
        key: _form,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (widget.mensagem case final String mensagem) ...[
              Text(mensagem),
              const SizedBox(height: 12),
            ],
            _senhaAtual(_senha, true),
            if (widget.exigeCodigo) ...[
              const SizedBox(height: 10),
              _codigoAutenticador(
                _codigo,
                true,
                aceitaRecuperacao: widget.aceitaRecuperacao,
              ),
            ],
          ],
        ),
      ),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.of(context).pop(),
        child: const Text('Voltar'),
      ),
      FilledButton(
        onPressed: () {
          if (!_form.currentState!.validate()) return;
          Navigator.of(context).pop<Dados>({
            'senha': _senha.text,
            if (widget.exigeCodigo) 'codigo': _codigo.text.trim(),
          });
        },
        child: Text(widget.acao),
      ),
    ],
  );
}

Widget _senhaAtual(TextEditingController senha, bool habilitado) =>
    TextFormField(
      controller: senha,
      enabled: habilitado,
      obscureText: true,
      enableSuggestions: false,
      autocorrect: false,
      maxLength: 128,
      decoration: const InputDecoration(
        labelText: 'Senha atual',
        counterText: '',
      ),
      validator: (valor) =>
          valor == null || valor.isEmpty ? 'Informe a senha atual.' : null,
    );

Widget _codigoAutenticador(
  TextEditingController codigo,
  bool habilitado, {
  bool aceitaRecuperacao = false,
}) => TextFormField(
  controller: codigo,
  enabled: habilitado,
  autocorrect: false,
  enableSuggestions: false,
  decoration: InputDecoration(
    labelText: aceitaRecuperacao
        ? 'Código do autenticador ou de recuperação'
        : 'Código do autenticador',
  ),
  keyboardType: aceitaRecuperacao ? TextInputType.text : TextInputType.number,
  inputFormatters: [
    if (!aceitaRecuperacao) FilteringTextInputFormatter.digitsOnly,
  ],
  maxLength: aceitaRecuperacao ? 32 : 6,
  validator: (valor) {
    final texto = valor?.trim() ?? '';
    if (RegExp(r'^[0-9]{6}$').hasMatch(texto) ||
        (aceitaRecuperacao && RegExp(r'^[0-9a-fA-F]{32}$').hasMatch(texto)))
      return null;
    return aceitaRecuperacao
        ? 'Confira o código informado.'
        : 'Informe os seis dígitos.';
  },
);

class _ConfirmarAutenticadorTela extends StatefulWidget {
  const _ConfirmarAutenticadorTela({required this.api, required this.cadastro});
  final ParallelMeApi api;
  final Dados cadastro;

  @override
  State<_ConfirmarAutenticadorTela> createState() =>
      _ConfirmarAutenticadorTelaState();
}

class _ConfirmarAutenticadorTelaState
    extends State<_ConfirmarAutenticadorTela> {
  final _form = GlobalKey<FormState>();
  final _senha = TextEditingController();
  final _codigo = TextEditingController();
  bool _ocupada = false;
  String? _erro;

  @override
  void dispose() {
    _senha.dispose();
    _codigo.dispose();
    super.dispose();
  }

  Future<void> _confirmar() async {
    if (_ocupada || !_form.currentState!.validate()) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      final resposta = await widget.api.gravar(
        'POST',
        '$_rota/cadastro/${widget.cadastro['id']}/confirmacao',
        {'senha': _senha.text, 'codigo': _codigo.text.trim()},
      );
      if (!mounted) return;
      _senha.clear();
      _codigo.clear();
      await _mostrarCodigos(context, resposta);
      if (mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupada = false;
          _erro = _erroTotp(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) {
    final uri = widget.cadastro['uri'] as String?;
    final segredo = widget.cadastro['segredo'] as String?;
    return PopScope(
      canPop: !_ocupada,
      child: Scaffold(
        appBar: AppBar(title: const Text('Configurar autenticador')),
        body: Form(
          key: _form,
          child: ColunaCentral(
            largura: 660,
            children: [
              if (uri != null && segredo != null)
                PainelCosmos(
                  child: Column(
                    children: [
                      const Text(
                        'Escaneie o QR no autenticador ou digite a chave manualmente.',
                      ),
                      const SizedBox(height: 12),
                      QrImageView(
                        data: uri,
                        size: 200,
                        backgroundColor: Colors.white,
                        semanticsLabel: 'QR do autenticador da sua conta',
                      ),
                      const SizedBox(height: 12),
                      SelectableText(segredo, textAlign: TextAlign.center),
                    ],
                  ),
                )
              else
                const Aviso(
                  'Se a chave já foi adicionada ao seu autenticador, confirme com o código atual.',
                ),
              const SizedBox(height: 12),
              Text(
                'Validade · ${horarioFormatado(context, widget.cadastro['expiraEm'] as String)}',
              ),
              const SizedBox(height: 12),
              const Text(
                'Ao ativar, você precisará entrar novamente nos outros dispositivos.',
              ),
              const SizedBox(height: 12),
              _senhaAtual(_senha, !_ocupada),
              const SizedBox(height: 10),
              _codigoAutenticador(_codigo, !_ocupada),
              const SizedBox(height: 12),
              if (_erro != null) ...[
                Aviso(_erro!, erro: true),
                const SizedBox(height: 10),
              ],
              AcaoPrincipal(
                'Confirmar ativação',
                ocupado: _ocupada,
                acao: _confirmar,
              ),
            ],
          ),
        ),
      ),
    );
  }
}

Future<void> _mostrarCodigos(BuildContext context, Object? resposta) {
  final codigos = objeto(resposta)['codigos'];
  if (codigos is! List ||
      codigos.isEmpty ||
      codigos.any((item) => item is! String)) {
    throw const ApiFalha(
      'A API não retornou os códigos. Consulte o estado do autenticador antes de tentar de novo.',
    );
  }
  return Navigator.of(context).push<void>(
    MaterialPageRoute(
      builder: (_) => _CodigosRecuperacaoTela(codigos: codigos.cast<String>()),
    ),
  );
}

class _CodigosRecuperacaoTela extends StatelessWidget {
  const _CodigosRecuperacaoTela({required this.codigos});
  final List<String> codigos;

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: false,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Códigos de recuperação'),
        automaticallyImplyLeading: false,
      ),
      body: ColunaCentral(
        largura: 650,
        children: [
          const Aviso(
            'Guarde os códigos em local seguro. Cada código pode ser usado uma vez e só aparece nesta tela.',
          ),
          const SizedBox(height: 12),
          PainelCosmos(
            child: SelectableText(
              codigos.join('\n'),
              style: const TextStyle(fontFamily: 'monospace', height: 1.8),
            ),
          ),
          const SizedBox(height: 14),
          AcaoPrincipal(
            'Concluir',
            acao: () async {
              final sair = await confirmarAcao(
                context,
                'Concluir configuração?',
                'Confirme que guardou os códigos antes de fechar.',
                'Concluir',
              );
              if (sair && context.mounted) Navigator.of(context).pop();
            },
          ),
        ],
      ),
    ),
  );
}

class _HistoricoAutenticadorTela extends StatelessWidget {
  const _HistoricoAutenticadorTela({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Histórico do autenticador')),
    body: ListaPaginada(
      api: api,
      rota: '$_rota/historico',
      vazia: 'Nenhum evento registrado.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Card(
                child: ListTile(
                  leading: const Icon(Icons.history_rounded),
                  title: Text(
                    _eventos[item['tipo']] ?? 'Configuração alterada',
                  ),
                  subtitle: Text(
                    horarioFormatado(context, item['dataEvento'] as String),
                  ),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
