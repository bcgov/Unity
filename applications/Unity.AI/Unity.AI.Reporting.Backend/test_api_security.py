"""Error-response regressions; run with python -m unittest test_api_security.

External AI, database and authentication dependencies are stubbed; Flask handles real HTTP responses.
"""
import importlib.util
import os
import sys
import unittest
from unittest import mock


def load_api():
    dependencies = {
        name: mock.MagicMock()
        for name in (
            "flask_cors", "openai", "ai_models", "config", "llm_client", "database",
            "metabase", "chat", "sql_generator", "model_generator", "auth",
            "tenant_registry", "embeddings", "static_routes", "cache_reranker",
        )
    }
    dependencies["config"].config.app.flask_env = "production"
    dependencies["config"].config.app.debug = False
    dependencies["config"].config.app.testing = True
    dependencies["auth"].require_auth = lambda handler: handler
    dependencies["auth"].require_data_model_permission = lambda handler: handler
    for name in (
        "RateLimitError", "APITimeoutError", "APIConnectionError",
        "AuthenticationError", "PermissionDeniedError", "APIStatusError",
    ):
        setattr(dependencies["openai"], name, type(name, (Exception,), {}))

    path = os.path.join(os.path.dirname(__file__), "src", "api.py")
    spec = importlib.util.spec_from_file_location("api_security_test_subject", path)
    module = importlib.util.module_from_spec(spec)
    dependencies[spec.name] = module
    with mock.patch.dict(sys.modules, dependencies):
        spec.loader.exec_module(module)
    return module


api = load_api()


class ErrorResponseSecurityTests(unittest.TestCase):
    def test_sql_errors_keep_categories_without_exposing_exception_details(self):
        marker = "INTERNAL_SECRET: credential and database diagnostics"
        cases = (
            (api.openai.RateLimitError(marker), 429, "rate_limit"),
            (api.openai.APITimeoutError(marker), 503, "connection_error"),
            (api.openai.AuthenticationError(marker), 503, "server_error"),
            (api.openai.APIStatusError(marker), 500, "server_error"),
            (RuntimeError(marker), 500, "server_error"),
        )
        for error, expected_status, expected_type in cases:
            with self.subTest(error=type(error).__name__), api.app.app_context():
                with self.assertLogs(api.logger, "ERROR") as logs:
                    response, status = api._classify_sql_generation_error(error)
                self.assertEqual(status, expected_status)
                self.assertEqual(response.get_json()["error_type"], expected_type)
                self.assertEqual(set(response.get_json()), {"error_type", "message"})
                self.assertNotIn(marker, response.get_data(as_text=True))
                self.assertIn(marker, "\n".join(logs.output))

    def test_ask_failure_keeps_diagnostics_server_side(self):
        marker = "INTERNAL_SECRET: private upstream endpoint and credentials"
        failing_request = mock.AsyncMock(side_effect=RuntimeError(marker))
        with mock.patch.object(api, "_async_ask", failing_request):
            with self.assertLogs(api.logger, "ERROR") as logs:
                response = api.app.test_client().post("/api/ask", json={"question": "test"})

        self.assertEqual(response.status_code, 500)
        self.assertEqual(response.get_json(), {
            "error_type": "server_error",
            "message": "Something went wrong on our end. Please try again.",
        })
        self.assertNotIn(marker, response.get_data(as_text=True))
        self.assertIn(marker, "\n".join(logs.output))


if __name__ == "__main__":
    unittest.main()
