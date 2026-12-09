import '../System.css';
import { createLogsHubConnection } from '../../../lib/hubFactory';
import { superviseHub } from '../../../lib/hubSupervisor';
import { LoaderSegment } from '../../Shared';
import LogTable from './LogTable';
import { Component } from 'react';

const initialState = {
  connected: false,
  logs: [],
};

const maxLogs = 500;

class Live extends Component {
  constructor(props) {
    super(props);

    this.state = initialState;
  }

  componentDidMount() {
    const logsHub = createLogsHubConnection();

    logsHub.on('buffer', (buffer) => {
      this.setState({
        connected: true,
        logs: buffer.reverse().slice(0, maxLogs).map(this.withId),
      });
    });

    logsHub.on('log', (log) => {
      const record = this.withId(log);

      this.setState((previousState) => ({
        connected: true,
        logs: [record].concat(previousState.logs).slice(0, maxLogs),
      }));
    });

    // a drop is reconnected with the logs left on screen; the server sends
    // its buffer again to the new connection, which replaces them
    this.supervisor = superviseHub(logsHub);
    this.connect();
  }

  componentWillUnmount() {
    this.supervisor?.stop();
  }

  connect = async () => {
    try {
      await this.supervisor.start();
    } catch (error) {
      console.error(error);
    }
  };

  nextId = 0;

  withId = (log) => ({ ...log, id: this.nextId++ });

  render() {
    const { connected, logs } = this.state;

    return (
      <div className="logs">
        {!connected && <LoaderSegment />}
        {connected && <LogTable logs={logs} />}
      </div>
    );
  }
}

export default Live;
