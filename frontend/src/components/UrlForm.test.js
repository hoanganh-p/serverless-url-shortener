import React from 'react';
import { act } from 'react';
import { Simulate } from 'react-dom/test-utils';
import { createRoot } from 'react-dom/client';
import UrlForm from './UrlForm';

globalThis.IS_REACT_ACT_ENVIRONMENT = true;

describe('UrlForm', () => {
  let container;
  let root;

  beforeEach(() => {
    container = document.createElement('div');
    document.body.appendChild(container);
    root = createRoot(container);
  });

  afterEach(() => {
    act(() => root.unmount());
    container.remove();
  });

  it('submits the trimmed URL and clears the input', () => {
    const onSubmit = jest.fn();
    act(() => root.render(<UrlForm onSubmit={onSubmit} />));

    const input = container.querySelector('input');
    const form = container.querySelector('form');
    act(() => Simulate.change(input, { target: { value: ' https://example.com/path ' } }));
    act(() => Simulate.submit(form));

    expect(onSubmit).toHaveBeenCalledWith('https://example.com/path');
    expect(input.value).toBe('');
  });

  it('does not submit a blank URL', () => {
    const onSubmit = jest.fn();
    act(() => root.render(<UrlForm onSubmit={onSubmit} />));

    const input = container.querySelector('input');
    const form = container.querySelector('form');
    act(() => Simulate.change(input, { target: { value: '   ' } }));
    act(() => Simulate.submit(form));

    expect(onSubmit).not.toHaveBeenCalled();
  });
});
