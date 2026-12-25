namespace FixedIncome.Api.Authentication;

// RN-24: não dá para saber se o token vale. Separa o 503 do 401 no desafio.
public sealed class SigningKeyUnavailableException() : Exception("As chaves públicas estão indisponíveis.");
