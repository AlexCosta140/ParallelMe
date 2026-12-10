namespace ParallelMe.Tests.Integration.Comercial;

// Alguns testes do catálogo alteram planos compartilhados por outras operações SQL.
[CollectionDefinition("Comercial SQL exclusivo", DisableParallelization = true)]
public sealed class ComercialSqlCollection;
