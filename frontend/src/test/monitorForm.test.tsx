import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { MonitorForm } from '../components/MonitorForm';
import { parseProblemDetails } from '../utils/problemDetails';

describe('MonitorForm validation', () => {
  it('rejects interval < 60, timeout > 30, and invalid URL before calling onSubmit', async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn();

    render(
      <MemoryRouter>
        <MonitorForm
          submitLabel="Create Monitor"
          cancelTo="/monitors"
          isSubmitting={false}
          serverError={null}
          onSubmit={onSubmit}
        />
      </MemoryRouter>,
    );

    await user.type(screen.getByLabelText(/monitor name/i), 'Payments API');

    const urlInput = screen.getByLabelText(/target url/i);
    await user.clear(urlInput);
    await user.type(urlInput, 'ftp://invalid.example.com');

    const intervalInput = screen.getByLabelText(/check interval/i);
    await user.clear(intervalInput);
    await user.type(intervalInput, '30');

    const timeoutInput = screen.getByLabelText(/timeout/i);
    await user.clear(timeoutInput);
    await user.type(timeoutInput, '45');

    await user.click(screen.getByRole('button', { name: /create monitor/i }));

    expect(onSubmit).not.toHaveBeenCalled();
    expect(
      screen.getByText(/only http:\/\/ and https:\/\/ urls are supported/i),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/check interval must be between 60 and 86,400 seconds/i),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/timeout must be between 1 and 30 seconds/i),
    ).toBeInTheDocument();
  });

  it('displays server-side ProblemDetails SSRF error directly under the URL field', () => {
    const ssrfError = parseProblemDetails(400, {
      title: 'Validation Failed',
      status: 400,
      errors: {
        Url: ['Target URL must not point to localhost or private IP addresses.'],
      },
    });

    render(
      <MemoryRouter>
        <MonitorForm
          submitLabel="Create Monitor"
          cancelTo="/monitors"
          isSubmitting={false}
          serverError={ssrfError}
          onSubmit={vi.fn()}
        />
      </MemoryRouter>,
    );

    expect(
      screen.getByText(/target url must not point to localhost or private ip addresses/i),
    ).toBeInTheDocument();
  });
});
