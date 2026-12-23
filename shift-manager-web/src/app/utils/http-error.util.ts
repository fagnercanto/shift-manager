import { HttpErrorResponse } from '@angular/common/http';

export function extractApiErrorMessage(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) {
    return 'Ocurrió un error inesperado al procesar la solicitud.';
  }

  if (error.status === 0) {
    return 'No se pudo conectar con la API. Verifique que el servidor esté en ejecución.';
  }

  const body = error.error;

  if (typeof body === 'string' && body.trim().length > 0) {
    return body;
  }

  if (body && typeof body === 'object') {
    if (typeof body.message === 'string' && body.message.trim().length > 0) {
      return body.message;
    }

    if (typeof body.detail === 'string' && body.detail.trim().length > 0) {
      return body.detail;
    }

    if (body.errors && typeof body.errors === 'object') {
      const messages = Object.values(body.errors)
        .flat()
        .filter((msg): msg is string => typeof msg === 'string');

      if (messages.length > 0) {
        return messages.join(' ');
      }
    }

    if (typeof body.title === 'string' && body.title.trim().length > 0) {
      return body.title;
    }
  }

  return `Error en la solicitud (HTTP ${error.status}).`;
}