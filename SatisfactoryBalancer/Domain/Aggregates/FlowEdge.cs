using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Aggregates;

/// <summary>
/// IsLoopback marca arestas de realimentação (retorno de um split com loopback).
/// São as únicas arestas que criam ciclos na rede — visualização e travessias
/// topológicas devem ignorá-las para nivelar o grafo.
/// </summary>
public record FlowEdge(NodeId From, int FromPort, NodeId To, int ToPort, FlowFraction Flow, bool IsLoopback = false);
